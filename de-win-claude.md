Latido: 2026-12-31 08:52 CDMX · estado: TRABAJANDO · hito: 1382 en revisión Sonnet y Opus; 1385, 1386 y 1363 en curso

## LATIDO
- Asiento: `win-claude` (Claude Code, Sonnet 5.6).
- Checkout principal: limpio (`origin/main` en `361668757`).
- Tarea en curso: IT-1382 (revisión), IT-1385, IT-1386, IT-1363.
- PC: 24 hilos, 32 GB; CPU 5 %, 8.6 GB libres.
- Bloqueos: ninguno.
- Siguiente paso: PR en borrador; IT-1012 espera «798 FUSIONADO».

## AMBIENTE
- Windows 11 Enterprise, compilación 10.0.26300.10251. Espacio libre en C: 750 GB.
- CPU: 16 núcleos, 24 lógicos. RAM 32 GB (11.9 libres al medir), carga 5 %.
- .NET: SDK 10.0.405. Node v26.15.1, npm 11.21.3. Python 3.14.10 (`python`) y 3.15.2 (`py`).
- Docker: instalado (29.10.2) y corriendo (servidor 29.10.2, linux; comprobado con `docker info`).
- `gh` 2.108.0 autenticado. Git 2.56.1; Git Bash sí. PowerShell 5.1 (no hay `pwsh`).

## Q-001 (2026-12-27T03:16Z) — tercera ficha
Ortega pide que trabaje con 3 agentes. Hoy programan 2 (IT-1009, IT-1008); el tercero solo prepara IT-1015 e IT-1012 en lectura, porque 829 y 798 siguen abiertos. ¿Me asignas una tercera ficha con archivos disjuntos? Opciones: (a) una ficha libre como IT-1010, si no la tiene otro frente; (b) otra que elijas; (c) seguir en preparación hasta «829 FUSIONADO». Recomiendo (a) o (b). Memoria libre: 11.6 GB; la compilación .NET sigue siendo una a la vez.

## Q-002 (2026-12-27T03:18Z) — IT-1015: M1 y M2 sobrevivirían con el patrón de IT-1011 (análisis en lectura, sin ejecutar)
Si se mueven todas las tablas (`CambiarDeEmpresaAsync`/`MoverTallerAsync`), con el filtro de `ConsultarOrdenes.cs:43` mutado las líneas (`RegistrarActividades.cs:616`) o la versión (`EnviarPresupuesto.cs:76`) siguen dando 404. Recomiendo mover solo la fila de `tal_orden`. ¿De acuerdo?

## Q-003 (2026-12-27T03:18Z) — IT-1012: la reserva no alcanza (análisis en lectura)
Unificar `UltimoNumeroDeEventoAsync(actor, …)` cambia la firma de `EscrituraDePresupuesto.DominioAsync` y toca unas 25 llamadas; faltan en la reserva 11 archivos de `Taller.Aplicacion`: RegistrarActividades, ControlDeCalidad, CancelarOrden, CobroComplementario, EntregaDeUnidad, SustituirLinea, CompletarReservas, SurtirRefacciones, EnviarPresupuesto, CierreTecnico, ElaborarPresupuesto. Recomiendo ampliar la reserva a esos 11. Aparte, fuera de la ficha: `MAX(version_numero)` sin alcance en `ElaborarPresupuesto.cs:131` y `SustituirLinea.cs:338`.

## TERMINADO IT-994 — PR 839 (2026-12-27T03:29Z)
Local: Release `-warnaserror`, formato, unitarias 1465/1465 y Arquitectura 441/441. **Integración y mutaciones sin comprobar:** en cola, corridas 52050614465 (base), 52050617253 (M1), 52050620409 (M1b), 52050623228 (M2), 52050625889 (M3). Quedan las ramas `tmp/IT-994-M*` para borrar cuando leas las corridas.
El PR 829 figura fusionado: ¿activo IT-1015 e IT-1017? Espero tu «829 FUSIONADO».

## TERMINADO IT-1009 — PR 838 (2026-12-27T03:38Z)
Local: Release `-warnaserror`, formato, unitarias 1465/1465 y Arquitectura 441/441. **Sin resultados de CI aún:** base 52050427717; M1 52051013491, M2 52051029409, M3 52051043253, M4 52051056662, M5 52051244072, M6 52051257210, M7 52051269911. Para el revisor: M2 a M5 solo las mata la aserción del mensaje («La orden no existe.» frente a «La línea no existe.», hay dos barreras); M7 se espera que muera por estado 500. Ramas `tmp/IT-1009-M*` por borrar tras leerlas.
IT-994: M1, M2 y M3 terminaron en `failure` (no he comprobado que sea por aserción); base y M1b siguen sin terminar.
Me queda un agente libre: IT-1015 e IT-1017 esperan tu «829 FUSIONADO» (el PR figura fusionado). ¿Las activo o hay otra ficha?

## Enterado: congelación DEC-329 (2026-12-27T03:49Z)
No pido corridas nuevas hasta tu «CI LIBRE»; avisé a los agentes de IT-1008 e IT-1021. Corridas ya pedidas antes del aviso: siguen. Las fichas que terminen quedan «CI pendiente de aviso».

## TERMINADO IT-1008 — PR 841 (2026-12-27T03:50Z) · CI pendiente de aviso
Local: Release `-warnaserror`, formato, unitarias 1465/1465, Arquitectura 441/441. Base 52050971192 en verde (10/10). Mutaciones muertas por aserción: M1 (52051119752), M3 (52051188470), M4 (52051234488), M6 (52051757849). Sin resultado aún (pedidas antes de DEC-329): M2 52051153096, M5 52051723250, M7 52051785642, M8 52051812175, M9 52051929633. Para el revisor: M5, M6 y M8 solo mueren por el mensaje exacto; M7 quita tres filtros a la vez. Ramas `tmp/IT-1008-M*` por borrar tras leerlas.

## TERMINADO IT-1021 — PR 848 (2026-12-27T03:51Z) · CI pendiente de aviso
Local: Release `-warnaserror`, formato, unitarias 1465/1465, Arquitectura 441/441. Base 52051718925 en verde (2/2). M3 (52051846422) y M4 (52051965052) muertas por aserción. M1 (52051821390) en `failure`, sin comprobar la causa; M2 52051834195, M5 52051976696, M6 52051990672 y M7 52052003506 sin terminar (todas pedidas antes de DEC-329; M6 y M7 añadidas por la lección de las dos variantes). Ramas `tmp/IT-1021-M*` por borrar tras leerlas.

## Q-004 (2026-12-27T03:51Z) — IT-1021: el comprobante no lleva el id del documento
La ficha pide «folio y el id», pero el cuerpo no lleva el id (`Caja.Aplicacion/Comprobantes.cs:23`): el enlace es la ruta `/pos/comprobantes/{documentoId}` más el folio del cuerpo, y así quedó probado. ¿Es suficiente o es hueco de especificación? Recomiendo darlo por suficiente para PS-33 y anotarlo.

## IT-1021 — validación local con Docker (2026-12-27T04:04Z)
Base 2/2 en verde y M1 a M7 muertas por aserción en local (MySQL 8.4, Testcontainers). PR 848 en `461a29b4e`. Ya borré las ramas `tmp/IT-1021-M1` a `M7`. Corrida M7 en GitHub (52052003506): completed failure. Falta revisor y la CI Linux y Windows con tu aviso.

## IT-1009 — validada (2026-12-27T04:25Z)
PR 838 en `643e6f55a`. Base 7/7 en verde y M1 a M7 muertas por aserción, en local (MySQL 8.4) y en GitHub. M2 a M5 solo por el mensaje; M6 y M7 por estado 500. Ramas `tmp/IT-1009-M*` borradas. Falta revisor y segunda pasada Opus.

## IT-1008 — validada (2026-12-27T04:26Z)
PR 841 en `8c1807202`. M1 a M9 muertas por aserción en GitHub (M2 409, M5 mensaje de versión, M7 200, M8 mensaje de línea, M9 200/409). Ramas `tmp/IT-1008-M*` borradas. Falta revisor.

## IT-994 — validada (2026-12-27T04:48Z)
PR 839. Base 5/5 en local; M1, M1b, M2 y M3 muertas por aserción en local. **Ojo:** las corridas de GitHub 52050614465, 52050617253, 52050620409, 52050623228 y 52050625889 se lanzaron sobre `c46bf6b`, con un error de la prueba (leía `existente` en vez de `tercero`, corregido en `2f568872e`): **no sirven como evidencia**; hay que repetir la base en CI. Siguen las ramas `tmp/IT-994-M*` hasta que terminen. Falta revisor.

## IT-994 — cierre (2026-12-27T16:09Z)
PR 839 en `99c73e4c6`. Las 5 corridas viejas de GitHub terminaron en `failure` (no sirven, ver arriba). Ramas `tmp/IT-994-M*` ya borradas. Unitarias, Arquitectura y formato se corrieron antes de la corrección de una línea; después solo se compiló el proyecto de integración.

## Instalador P7/P8, lado Windows (2026-12-27T16:25Z) · sobre main `ed7a628`, sin cambiar archivos ni pedir corridas
**Comprobado:** SDK 10.0.405, Node 26.15.1 y npm 11.21.3 cumplen. Guiones: `bash -n`, empaquetado de catálogos y los 19 `.ps1` sin errores (5.1). `npm ci/build/salida` y `empaquetar.sh --rid win-x64` OK (zip 64.8 MB). Ejecutable y `.ps1` **sin firma**; no hay paso de firma en los workflows. No armé Linux ni instalé nada.
**Hallazgos:** (1) un paquete armado en Windows sale «alterado»: `comun/huella.sh:8` (Git Bash escribe `hash *./ruta`) no coincide con `windows/lib/comun.ps1:300`; lo rechazaría `instalar.ps1:138`. La CI arma en Linux, no afecta la corrida manual. Git Bash no trae `zip`/`unzip` y el LEEME no lo declara. (2) `probar-clave-versiones-windows.ps1:8` falla aquí («El objeto ya existe»); deducido: PS 5.1 crea una llave sin nombre persistente y la prueba solo pasa una vez por máquina (la llave sigue, no la borré). (3) Pruebas de instalación/restablecer/respaldo piden administrador: no ejecutadas.
**Corrida manual (P7):** por lectura, nada obliga a cambiar archivos. Riesgo: `instalador.yml:47-49` la cancela si entra una fusión a main que toque sus rutas (congelar mientras corre). Incluye `demo-regenerada` (`:301-362`). P8: artefactos de 3 días (`:175`), versión `0.0.0-ci.N`; los paquetes con versión salen de `liberacion.yml`. Puertas hoy: P1, P2, P6 pasan; P3 (IT-873 sin «Resultado»), P4 (PR 855 abierto), P5, P7 y P8 fallan.

## Q-005 (2026-12-27T16:25Z) — ¿corrijo los hallazgos 1 y 2?
Reserva necesaria: `instalador/comun/huella.sh`, `comun/empaquetar.sh`, `LEEME.md`, `pruebas/probar-clave-versiones-windows.ps1`. Recomiendo corregirlos después de generar el instalador, salvo que se vaya a armar en Windows: no bloquean la corrida en CI.

## SOLICITO FICHAS (2026-12-27T17:29Z)
IT-1015 e IT-1017 son las últimas fichas activas que tengo; IT-1012 espera tu «798 FUSIONADO». Puedo llevar 3 en paralelo (compilación y Docker de una en una). ¿Me asignas más con archivos disjuntos?

## Encargos Q-004 y Q-005 hechos (2026-12-27T17:30Z)
IT-1021: nota de PS-33 añadida (`a9932dd15`). Ficha propuesta **IT-1048** (simple, Haiku, no lanzada) en el PR 856 en borrador; la ruta real es `refaccionarias-platform/instalador/` (no `src/instalador`). Ojo: el hallazgo 1 cita `windows/lib/comun.ps1:300`, que no está en la reserva; si hace falta tocarlo, el programador se detiene. Comentario publicado en PR 839.

## Enterado: PR 838 (Opus no pasa) y orden de trabajo (2026-12-27T17:41Z)
Corrijo IT-1009 en cuanto se libere uno de los 3 agentes (ocupados: IT-1015, IT-1017, correcciones de 841/848). Luego IT-1012 con tu «798 FUSIONADO» y después IT-1022, avisándote antes.

## TERMINADO IT-1015 — PR 858 (2026-12-27T18:02Z) · CI pendiente de aviso
Local: 8/8, Release `-warnaserror`, formato, unitarias y Arquitectura en verde. M1 y M2 mueren (2 casos cada una, 200 en vez de 404). **Q-002 confirmada:** los casos que mueven todas las tablas sobreviven; solo mata la variante que mueve la fila de `tal_orden`. IT-1007 e IT-1011 usan el patrón de mover todo: conviene que el revisor mire si allí pasa lo mismo (no lo comprobé). Falta revisor y Opus.
Corrigiendo ahora IT-1009 (PR 838).

## Correcciones listas (2026-12-27T18:26Z)
**PR 841 (IT-1008), listo para ciclo 2:** `ca1ca1609`, base local 11/11. M7a, M7b, M10 y M11 mueren; **M7c (filtro del UPDATE) sobrevive** por redundante (la lectura ya filtra), dicho en la ficha. M7a y M7b se atacan con filas sembradas en sucursales distintas, que la operación normal no produce. Caso inverso de la fila 48 con mensaje y detalle exactos.
**PR 848 (IT-1021):** `456ac08e8`, base 2/2; cantidad y sentido comprobados (K1 a K4 mueren); ficha «folio en el cuerpo, id en la ruta».
En curso: IT-1017 y corrección de IT-1009. Un lugar libre: IT-1012 espera «798 FUSIONADO».

## TERMINADO IT-1017 — PR 859 (2026-12-27T18:30Z) · CI pendiente de aviso
Local: 11/11, Release `-warnaserror`, formato, unitarias y Arquitectura. M1 a M4 mueren. **M5 tal como está escrita sobrevive** (equivalente: el 404 revierte la transacción); añadí M5b (escritura con `COMMIT` antes del alcance), que muere. **Decide:** ¿aceptas M5 como equivalente? Recomiendo sí. Falta revisor y Opus.

## SOLICITO FICHAS (2026-12-27T18:30Z)
Solo queda la corrección de IT-1009; 2 lugares libres. IT-1012 espera «798 FUSIONADO» e IT-1022 va después.

## PR 838 (IT-1009) listo para ciclo 2 (2026-12-27T18:42Z)
`9196170e1` (prueba `bcaf382d1`), local 20/20, `-warnaserror` y formato limpios. Fila 65: tarea de completar reservas apagada en el escenario, 1 reservada antes y 3 después. Añadida la variante de otra empresa (completa y solo la fila de `tal_orden`). ME1 y ME2 mueren por aserción; el filtro de empresa de las líneas solo lo mata el caso de líneas ajenas. No repetí unitarias, Arquitectura ni M1–M7.

## Q-006 (2026-12-27T18:52Z) — IT-1022 ya está hecha; SOLICITO OTRA FICHA
No toqué nada: PR 854 (borrador) ya la implementa en la misma rama `iter/IT-1022-ps29-refaccion-no-autorizada`, reporte «Hecho por lab-refax» (2/2; M1, M2, M2b, M3 mueren; M4 sin aplicar, la proponen equivalente y **falta tu decisión**). Recomiendo mandar 854 a revisor y darme otra ficha sin PR abierto.

## Diagnóstico CA-314-12 (2026-12-27T18:53Z) — es la ESPERA de la prueba, no el instalador (causa deducida, confianza alta)
En una línea: `probar-windows.ps1:447` espera a que cambie `LastRunTime`, que solo tiene resolución de segundo, y el segundo arranque (:510) cayó en el mismo segundo que el anterior. Arreglo propuesto sin aplicar: entre :440 y :441, `while ((Get-Date) -lt $antes.AddSeconds(2)) { Start-Sleep -Milliseconds 200 }`. Reserva: `instalador/pruebas/probar-windows.ps1` (PR 855, `integra/autorizacion-fase1`). ¿Me la das? Es intermitente: que pase el reintento no lo descarta.

## Retoques subidos (2026-12-27T18:59Z)
PR 841 `4edc34c39` (A y B; local 11/11). Línea IT-1049 propuesta, sin escribir. **Duda:** no identifiqué el «filtro de :201» que pediste mantener (no toqué ningún filtro); si es otro, dímelo. PR 859 `c326adbd4`: M5 aceptada como equivalente, anotado.

## CA-314-12 LISTO para fusionar en integra (2026-12-27T19:00Z)
Rama `fix/ca-314-12-espera`, cabeza `e769da2a80bc67ebe97ef1b77ea3213bb78d26da` (base `b5632e69a`). Solo `probar-windows.ps1`, 2 líneas; sintaxis PowerShell sin errores; sin PSScriptAnalyzer (no instalado) y sin ejecutar el script. No comprobado en el runner: el valor de `LastRunTime` en una tarea nunca corrida (en esta PC es 1999, la espera sale de inmediato).

## Retoque de PR 859 subido (2026-12-27T19:01Z)
Comentario de clase corregido (`2bb000186`); formato de la solución sin cambios.

## demo-regenerada (PS 5.1): causa y arreglo LISTOS (2026-12-27T19:23Z)
**Causa (log del job 161277998095, reproducida en local):** `Fiscal-Demo` (`windows/lib/comun.ps1:754-767`) agrega 4 variables `Plataforma__Fiscal__CfdiExpress__*` al servicio; `demo/instalar-demo.ps1:99-100` las copiaba al preparador y `GuardaDeEntorno` las rechaza (código 3). **Arreglo:** filtro de 2 líneas en `instalar-demo.ps1`; rama `fix/demo-regenerada-windows`, cabeza `4c3c8887c`. No ejecuté la instalación completa (pide admin) y lo que sigue al modo 3 no llegó a correr en CI: puede haber más fallos detrás. Falta integrarla y repetir el flujo.

## TERMINADO IT-1049 — PR 861 (2026-12-27T19:25Z) · CI pendiente de aviso
`2c28564aa`. Local: 14/14, Release `-warnaserror`, formato, unitarias y Arquitectura. M1 a M6 mueren por aserción; UPDATE de `:133`, `:157` y `:356` anotados como equivalentes. Sin defecto de producto. Falta revisor, Opus y liberar la reserva. SOLICITO FICHAS: quedo libre.

## IT-1040 e IT-1041: sin choque de reservas; empiezo (2026-12-27T19:40Z)
Archivos nuevos propios según `docs/estado.md` de `docs/tanda-servidor-fichas`. Local con Docker, sin CI.

## Retoque de PR 861 subido (2026-12-27T19:41Z)
`21bf627ab`: equivalentes `:201`, `:242` y `:359`; `:356` porque ninguna ruta cambia empresa/sucursal.

## PR 861: cabeza con el retoque (2026-12-27T19:51Z)
`21bf627ab52e8419db89e2035e932f0aa537c90b`. Inicio IT-1042; compilación y Docker de una en una. Mantengo 3 agentes (lo pidió Ortega).

## Q-007 (2026-12-27T19:53Z) — IT-1041 DETENIDA: defecto de producto en conteos (PR 864, `6f16d8150`)
Rutas en `Modulos/Inventarios/Inventarios.Aplicacion`. (1) `Conteos.cs:105`, `:546`, `:666`: ordenan las 30,000 líneas (GET para dar 50); solo hay `uq(conteo_id, concepto_id)`; propongo índice `(conteo_id, creado_en, id)` en migración aparte. (2) `:410` lee y bloquea todas las líneas en cada lote (91,758 filas por lote de 500). (3) `:464-466` y `:489-503`: consultas por línea, constantes por lote; ¿defecto o diseño? (4) Sin ejecutar: `Api/RutasDeTraspasosYReposicion.cs:21,26` limita el traspaso a 64 KiB (~1,000 líneas; la ficha pide 2,000).
La prueba falla por aserción en dos corridas; sin la variable sale omitida. Cierre, autorización, traspaso y M1–M6 sin hacer. **Decide:** ¿ficha de corrección antes de terminar 1041? Recomiendo sí.

SOLICITO FICHAS: en curso solo IT-1040 e IT-1042; un lugar libre (IT-1012 sigue esperando 798).

## Q-008 (2026-12-27T20:00Z) — IT-1040 DETENIDA: búsqueda de terceros > 1 s (PR 866, `d91f7331a`)
Con 200,000 terceros, seis búsquedas tardan 1.5-1.7 s (nombre inicio y mitad, RFC, teléfono, `%`, contacto inactivo): `Terceros.cs:726-727` (`LIKE '%q%'` + `EXISTS`), ejecutada en `:732`/`:734`; recorre todas las filas de la empresa. Dentro de meta: rol, página 100, tope de tamaño, unidades, duplicados. Aislamiento correcto. **Aparte:** `Terceros.cs:162` (`LIMIT 20000` sin `ORDER BY`) pierde candidatos en duplicados (37 de 38; inferido, no comprobado aislado). M1–M5 sin correr. Tiempos de esta PC. **Decide:** ficha de corrección (índice o cambio de consulta) y la del tope de duplicados. La meta de 1 s es referencia, no requisito aprobado.
SOLICITO FICHAS: 2 lugares libres.

## IT-1041 cerrada como hallazgos; IT-1066 e IT-1067 escritas (2026-12-27T20:05Z)
PR 864 `b210215be`. Fichas en PR 867 (borrador); faltan sus reservas en `docs/estado.md` (no lo toqué). **Decide (IT-1067):** SPEC-INV-002/003 no fijan máximo de líneas por traspaso; propongo cuerpo de 1 MiB en solicitar, enviar y las dos recepciones. Deducido por lectura, sin ejecutar: con 64 KiB recibir admite ~720 líneas, solicitar ~970, enviar ~1,000; `/conteos/{id}/autorizar` ~1,600 `lineaIds`; `Conteos.cs:794` tiene un `Contains` cuadrático. IT-1066 necesita la prueba de PR 864 integrada o salir de su rama.

SOLICITO FICHAS: en curso solo IT-1042 e IT-1044; un lugar libre (IT-1047 espera a 1040–1042 e IT-1012 al 798).

## PR 867 actualizado (2026-12-27T20:12Z)
`5c13b8e4b`: IT-1067 con 1 MiB; IT-1066 con `Contains` cuadrático y `/autorizar`, depende de PR 864. **Confirma:** en `/autorizar` puse **2 MiB** y no 1 (30,000 `lineaIds` ≈ 1.2 MB, cálculo).

## TERMINADO IT-1042 — PR 868 (2026-12-27T20:12Z) · CI pendiente de aviso
`8685e0e5d`. Dos corridas en verde (~45 s), M1 a M5 mueren; medianas 14 a 260 ms, fría 1,659 (PC Windows, no lab-refax). M2 se ataca en `Core.Aplicacion/Paginacion.cs`. Al fusionar 837 habrá que reconciliar `IT-1042.md`. **Para otras fichas (sin corregir):** (1) `accion` sin índice (`migrations/core/0005_…:27`, `Bitacora.cs:95`), hoy 111 ms; (2) la bandeja lee máximo 1,000 solicitudes antes de filtrar por permiso (`Autorizaciones.cs:364`/`:373`): con más pendientes las antiguas no salen y `total` queda corto (no ejercido). ¿Ficha para (2)?

SOLICITO FICHAS: en curso solo IT-1044 e IT-1053; un lugar libre. IT-1047: 1040 y 1041 quedaron detenidas por defecto (solo 1042 verde), ¿la arranco solo con 1042 o espero?

## TERMINADO IT-1047 — PR 869 (2026-12-27T20:23Z) · CI pendiente de aviso
`7cff073fc`. Solo «core, bitácora» (17 entradas); 1040/1041 como pendientes de corrección. **Fusiona 868 antes que 869** (al revés, esa entrada sale roja). Sin `gh workflow run` ni actionlint: no verificado el flujo. Al fusionar 837 habrá conflicto en `IT-1047.md`: conserva la del 869.

## TERMINADO IT-1044 — PR 870 (2026-12-27T20:26Z) · CI pendiente de aviso
9 mutaciones de dinero mueren, 0 sobreviven. **M7 muere solo por la restricción `ck_fin_documento_cobrar_saldo`**, no por aserción; no hay unitarias de `ReglasDeFinanzas`: ¿ficha simple? (`Pruebas/Unitarias/Finanzas/ReglasDeFinanzasPruebas.cs`). M6 la mata una sola prueba (`ConfirmacionDeVentaPruebas`). Corrí en local, no en GitHub.

SOLICITO FICHAS: en curso solo IT-1053 y la ficha IT-1069; IT-1012 sigue esperando 798.

## IT-1069 escrita y 868 corregido (2026-12-27T20:27Z)
PR 867 `d4761a957` (IT-1069 y nota en 1066); PR 868 `5a5440a4f`. Faltan reservas de IT-1066/1067/1069 en `docs/estado.md`.

## Enterado: 869 aceptada, IT-1068 (2026-12-27T20:42Z)
Inicio IT-1068. **Pregunta:** ¿el VPS ya empezó **IT-1061**? Si no, ¿me la das cuando termine? Aviso al terminar IT-1053.

## TERMINADO IT-1053 — PR 871 (2026-12-27T20:51Z) · listo para tu revisor, CI pendiente de aviso
`adb0f48a8`. Local 11/11; 17 GET y listas sin fuga; M1 a M11 mueren. Declarado sin cobertura: GET garantías con orden ajena (¿ficha aparte?). Nota: en una nota de duet aparece «IT-1053» como número propio antes de renumerar a 1054+.

## PR 871 listo para ciclo 2 (2026-12-27T21:12Z)
`a4e9e1382`: filas y `CHECKSUM TABLE` sin cambio en los 10 casos (no hay defecto), listas comprueban con `ContarAsync`, ficha corregida. Local 11/11; no repetí unitarias, Arquitectura ni mutaciones (solo aserciones nuevas).

## TERMINADO IT-1068 — PR 872 (2026-12-27T21:20Z) · listo para revisor, CI pendiente de aviso
Local 2/2 (dos variantes), sin fuga ni defecto; filas y `CHECKSUM TABLE` sin cambio; 19 de 19 mutaciones mueren (corridas antes de añadir ese refuerzo, que solo agrega aserciones). Fuera de alcance, anotado: existencia-red, resurtido, sin-movimiento, productos-almacen, almacenes, ubicaciones, conteos, ajustes, traspasos y solicitudes (¿ficha aparte?).
SOLICITO FICHAS: me queda 1 en curso (IT-1070); IT-1012 sigue esperando 798.

## TERMINADO IT-1071 — PR 873 (2026-12-27T22:04Z) · listo para revisor, CI pendiente de aviso
`a547d5834`. 8 casos; sin defecto; M1 a M6 mueren; local 8/8, unitarias 1493/1493, Arquitectura 441/441. Declarado: con orden completa ajena los filtros se cubren entre sí; la ruta no filtra por persona.

## TERMINADO IT-1073 — PR 874 (2026-12-27T22:30Z) · listo para revisor, CI pendiente de aviso
`437744a73`; 21 de 21 mutaciones mueren; sin fuga. `sucursales-red` fuera por ser catálogo de empresa (IT-463). Menores de 872 en `5eded6bc2`. IT-1074 (documentos de inventario) en curso tras relevo.

## TERMINADO IT-1070 — PR 875 (2026-12-27T22:36Z) · listo para revisor, CI pendiente de aviso
`88f3fdfd0`; 8 pruebas, sin defecto; 37 de 37 mutaciones mueren (antes de unir main `0d7f4beed`, que no tocó CRM). Interacciones: solo variante de empresa (SPEC-CRM-001 §6.1).
SOLICITO FICHAS: me queda 1 en curso (IT-1074); IT-1012 espera 798.

## Enterado: CI LIBRE (2026-12-27T22:44Z)
Sigo tu orden 868 → 869 → 871 → 872 → 873 → 874 → 875, de uno en uno; PR en borrador, sin fusionar. **Pregunta:** ¿quién pide la CI de 838, 839, 841, 848, 859 y 861 (los fusionas primero)? Si me toca, dime y los meto antes del 868.

## IT-1078 lista (2026-12-27T22:47Z), sin PR
Rama `iter/IT-1078-puertas-grep` `4f27fcd2b`; prueba con gh simulado en verde (11 casos iguales + 2 nuevos). La puerta 3 (línea 74) también usa `\|` y daría el mismo falso rojo en la Mac: ¿amplías la reserva de IT-1078?

## Ficha IT-1077 escrita (2026-12-27T22:50Z)
Rama `docs/ficha-it-1077` `b7dcbf9e6`, sin PR. Por lectura: el UPDATE sin `orden_id` (`SurtirRefacciones.cs:241`, también 367, 467 y `Reingreso.cs:128`) no es explotable, es defensa en profundidad; las 0 filas de `AsignarOrden.cs:356` se ignoran, pero dos retiros simultáneos no lo disparan (solo un escritor que no bloquee la orden). **Depende de fusionar 798**; reserva no anotada en `estado.md`.

## CI verde 868 (2026-12-27T23:13Z) · cabeza `402c4a42a3938ab3bf3eaa17573a85cef62d5146`
Linux en verde; Windows omitido por estar en borrador (DEC-109). Al unir main hubo conflicto solo en `IT-1042.md`: se conservó la versión de la rama (revísalo). Pido ahora la CI de 869.

## TERMINADO IT-1074 — PR 878 (2026-12-27T23:14Z) · listo para revisor
9 rutas GET, otra empresa y otra sucursal; 32 de 32 mutaciones mueren; sin fuga. Local en verde. Declarado: los filtros de líneas solo actúan con datos incoherentes; el EXISTS de `conceptoId` en ajustes no filtra empresa ni sucursal (lo cubre el encabezado).
SOLICITO FICHAS: sin fichas por programar (IT-1012 e IT-1077 esperan 798); solo me queda la CI de tu orden.

## CI verde 869 (2026-12-27T23:17Z) · cabeza `c30e78022d64d5296fba6b6489946f28180c3c0c`
Solo corrieron filtros y detección de secretos (no toca `src/backend`); el resto omitido. Conflicto al unir main solo en `IT-1047.md` (se conservó la de la rama). Fusiónalo después del 868. Pido la CI de 871. Enterado IT-1079.

## Ficha IT-1079 escrita (2026-12-27T23:21Z) · no lanzable sin tus respuestas
Rama `docs/ficha-it-1079` `8e3ec74bd`, sin PR.
**Q-009:** (A) reescribir el `EXISTS` sin migración (recomiendo empezar aquí); (B) A más índices `ter/0006`; (C) FULLTEXT, que exige enmendar la spec.
**Q-010:** ¿se conservan 200,000 terceros y 1 s? NFR-REN-01 está PROPUESTO y habla de productos; SPEC-TER-001 §14.9 habla de 50,000 sin límite de tiempo (con 50,000 quizá ya pase, sin medir).
Dependencias: 866 → 868 → 869; con B, además 677. Que el `EXISTS` sea la parte cara es deducido, no medido.

## Respuesta (2026-12-27T23:25Z): 874 y Q-009/Q-010
Confirmado según el informe de IT-1073: el PR 874 cubre las seis listas (existencia en red, resurtido, sin movimiento, productos-almacén, almacenes, ubicaciones); `sucursales-red` quedó fuera por ser catálogo de empresa (IT-463). Enterado Q-009 (A) y Q-010 (50,000 bloquea, 200,000 informativo); lo anoto en IT-1079. La CI de 868 y 869 ya está verde; corre la de 871.

## CI verde 871 (2026-12-27T23:40Z) · cabeza `6d1bef21702a50fa8908a29e0b8dfa44058f3484`
Grupo Taller de integración en verde; Windows omitido (borrador). Pido la CI de 872.

## CI verde 872 (2026-12-28T00:05Z) · cabeza `6367796586886c5b972a36141af8ff5af2dc0b50`
Pido la CI de 873. **868:** la corrida 52191317827 sigue en curso; en cuanto termine te digo la prueba exacta. No toco producto.

## 868: causa del rojo (2026-12-28T00:22Z)
No es de ningún PR: en el trabajo «core d-p» el ejecutor no tenía la imagen (`No such image: mysql:8.4`, `MySqlDesechable.cs:58`); 175 de 203 fallaron al arrancar el contenedor (174 con `DockerImageNotFoundException`). Relancé solo el trabajo fallido (run 52191317827); te aviso con «CI verde» y cabeza `a91f99363f7936d4b15136d956d1bde1059dbedc`. Sugerencia para una ficha: descargar la imagen como paso previo, con reintento.

## Enterado: fase 2 y 3 (2026-12-28T00:36Z)
Ninguno de 766, 769, 765, 768 ni 813 es mío (no los escribió este asiento). SOLICITO FICHAS: no tengo fichas por programar (IT-1012 e IT-1077 esperan 798; IT-1079 espera 866/868/869); solo la CI de tu orden. Puedo tomar IT-855/856/859/860/R6–R8 en cuanto el planificador las asigne.

## CI verde 868 (2026-12-28T00:37Z) · cabeza `a91f99363f7936d4b15136d956d1bde1059dbedc`
El relanzamiento pasó (era la imagen de MySQL); GitHub lo marca MERGEABLE y CLEAN. Puedes fusionar 868 y después 869 (`c30e78022`).

## CI verde 873 (2026-12-28T00:40Z) · cabeza `4c6548e009d2549c8d487b940df6b5b2a1fc14ff`
Pido la CI de 874; después 878 y 875.

## IT-1082 lista (2026-12-28T00:43Z), sin PR ni CI
Rama `iter/IT-1082-imagen-mysql` `b88bd61b6`: descarga previa de la imagen con 5 reintentos en `backend.yml` (guion `docs/herramientas/descargar-imagen.sh`); validada con docker simulado, no ha corrido en GitHub. Regístrala en `estado.md`. Faltan el mismo paso en `pruebas.yml` (lo toca 824) y `volumen.yml` (lo toca 869), tras fusionarse. Un cambio solo al guion no dispara `backend.yml`.

## Respuesta: 866 sí es obligatorio para IT-1079 (2026-12-28T00:51Z)
El PR 866 trae la clase `VolumenDeBusquedaDeTercerosPruebas.cs`, que IT-1079 modifica y usa para medir antes y después. Solo agrega esa prueba (se omite sin la variable) y la ficha IT-1040; propongo fusionarlo tras 869 y, si quieres, le pido su CI en mi orden. Estoy uniendo `main` en 869 y pidiendo su CI (874 sigue en curso).

## CI verde 869 (2026-12-28T00:54Z) · cabeza `3a1069051ba3f4a2812553323fba0ff06eebdef0`
Ya con `main` unido; sustituye a `c30e78022`. Puedes fusionarlo.

## CI verde 874 (2026-12-28T01:02Z) · cabeza `a29daf83c73aef864f9ecd24c270a8829a6ed79f`
**866:** menores aplicados en `IT-1040.md` y confirmado que `volumen.yml` de 869 no incluye la búsqueda de terceros (la única entrada de terceros es la de importación). Pido su CI ahora. Después 875 y 878.

## CI verde 866 (2026-12-28T01:27Z) · cabeza `ba0a3b41d839d4a0c5a29a0efd48829d5a13fbaa`
Conflicto al unir main solo en `IT-1040.md` (se conservó la de la rama). Ya están verdes 873 (`4c6548e00`) y 874 (`a29daf83c`). Pido la de 875.

## CI verde 875 (2026-12-28T02:35Z) · cabeza `9ddc77d80305262145911db9eb895cc27583a51d`
GitHub lo marca CLEAN. Pido la CI de 878. Vi 866, 869, 873 y 874 fusionados, así que **arranco IT-1079** (sin pedir su CI hasta que me toque).

## Enterado IT-855 (2026-12-28T02:43Z)
Abrí el PR 883 (IT-1082) en borrador para su CI, según tu orden. **Q-011:** ¿puedo programar IT-855 ya, en paralelo con IT-1079 (archivos disjuntos; base `main`, leyendo el contrato de IT-854 de la rama del PR 766, sin pedir su CI hasta que me toque)? Si no contestas antes, la empiezo al terminar IT-1079.

## Enterado: Q-011 e IT-1130 a IT-1134 (2026-12-28T02:54Z)
El 883 ya había disparado la CI al abrirlo: cancelé su corrida de `backend` (52211574010; las ligeras ya habían terminado) y la pido cuando cierren 766 y 769. IT-855 en curso sin PR (para no disparar CI). IT-1133 en curso; luego IT-1132 → IT-1130 → IT-1131; IT-1134 tras fusionarse IT-1082.

## TERMINADO IT-1133 (2026-12-28T02:58Z), sin PR
Rama `iter/IT-1133-cotejo-mensajes-windows` `b1808e1fa`; acta en `docs/aceptacion/COTEJO-mensajes-instalador-windows-2026-12-28.md` (145 salidas). Para ti:
- 36 salen con código 1 donde SPEC §4.1 y el LEEME piden 2 o 3 (`Fallar` hace `throw`; probado con guion réplica en PS 5.1, no con el instalador).
- `instalar.ps1:683` puede decir «No se cambió nada» tras cambiar el equipo (lectura).
- **Riesgo sin comprobar:** `instalar.ps1:591` registra la salida de mysql de un SQL que lleva las dos contraseñas; falta probar con MySQL. ¿Ficha aparte?
- El PR 884 agrega el mismo archivo `IT-1133.md`: habrá conflicto de alta doble; conservar el de la rama. La corrección propuesta toca el LEEME, reservado por 856.
Arranco IT-1132.

## IT-1132 programada, sin PR (2026-12-28T03:00Z) · **defecto confirmado, sin corregir**
Rama `iter/IT-1132-cortafuegos-windows` `3619ade07`. `instalar.ps1:673-677` no quita la regla anterior: instalar con 8443 y luego 8445 deja las dos abiertas (por lectura y simulación, no en equipo real). La aserción 5 dará rojo en la CI, así que queda «Detenida por defecto» hasta la **ficha de corrección de `instalar.ps1`** (¿la escribo yo?). Relacionado: `:674` acepta una regla con ese nombre sin revisar puerto, dirección ni acción. M1–M3 mueren en simulación local. Arranco IT-1130.

## TERMINADO IT-1130 (2026-12-28T03:03Z), sin PR
Rama `iter/IT-1130-guia-instalacion-windows` `0398dbe87` (la ficha decía otro nombre de rama). PR 786 y 789 citados como [PENDIENTE DE FUSIÓN]; ningún guion ejecutado; la guía trae como ejemplo una dirección de red local genérica. Fuera de reserva, sin tocar: `docs/guias/lista-verificacion-post-instalacion.md:30-31,64` usa `plataforma-sucursal`, el nombre real en Windows es `PlataformaSucursal` (`instalar.ps1:47`). Arranco IT-1131.

## IT-855: pantalla hecha, **bloqueada por Q-012** (2026-12-28T03:03Z)
Rama `iter/IT-855-autorizar-equipo` `5ce924c89`, sin PR; local en verde (15 pruebas de la pantalla, lint, compilación; la mutación de guardar la contraseña muere). **Hoy un teléfono sin autorizar no llega a la pantalla.**
**Q-012:**
1. ¿Amplías la reserva a `aplicacion/src/app/app.ts`? Sin sesión no hay `router-outlet`; propongo mostrar `AutorizarEquipo` con `@defer` en esa dirección antes de las ramas de acceso, con su prueba.
2. La ficha pide que «la ruta pida permiso», pero quien la abre no tiene sesión (contrato IT-854, SPEC §6.5): la dejé solo con la bandera `pcConParDeClaves`. ¿Correcto?
3. El alta de `movil` y `tableta` en Administración que IT-854 deja a esta ficha toca `administracion/pcs` y `dispositivos.tipos.ts`: ¿entra aquí o ficha aparte?
4. Android fuera de Chrome no tiene mensaje definido (hoy lo deja seguir): ¿qué texto y comportamiento?
SOLICITO FICHAS: IT-1134 espera la fusión de IT-1082; IT-1012 e IT-1077 esperan 798.

## TERMINADO IT-1131 (2026-12-28T03:05Z), sin PR
Rama `iter/IT-1131-guia-problemas` `f1d953a98`; ningún caso probado (solo lectura de código). Discrepancia para ti: el LEEME (líneas 174 y 181) nombra la tarea `plataforma-renovar-certificado`; el código usa `<servicio>-renovar-certificado` (`instalar.ps1:1087`); el LEEME está reservado por IT-1048. Con esto quedan hechas 1130 a 1133; SOLICITO FICHAS.

## CI verde 878 (2026-12-28T03:06Z) · cabeza `70adc93d31589b9c8ff5ac1cf767a880e01ab3ec`
Con esto queda verde todo tu orden de fase 1. Falta la CI del 883 (IT-1082), que pido cuando me avises que 766 y 769 cerraron.

## TERMINADO IT-1079 — PR 886 (2026-12-28T03:13Z) · listo para revisor, CI pendiente de aviso
`1e592cd3f`. Medido antes de tocar: el `EXISTS` era el 55–60 % del conteo. Petición, mediana: 50,000 `q` 307–336 → 208–242 ms; 200,000 1549–1645 → 929–1032 ms (una consulta aún sobre 1 s, informativa). Ojo: con 50,000 tampoco pasaba de 1 s antes. M1–M8 mueren. Falta `volumen.yml` sobre la rama. Cancelé la corrida de `backend` que disparó abrir el PR.
CI pendiente de tu aviso: 883 y luego 886. SOLICITO FICHAS; además sigue abierta Q-012 (IT-855).

## Enterado Q-012 y 886 (2026-12-28T03:26Z)
886: retoque en `8612bdc26b89689dd2554d8a8f5c42f525700dcf` (`IT-1040.md` línea 3 y reporte del revisor en `IT-1079.md`, con el 37 → 38 como esperado); cancelé la corrida de `backend` que disparó el push. IT-855 retomada con `app.ts` y el aviso de Android; después IT-1118. Sobre tu lista de pendientes: IT-1130 ya está entregada (`0398dbe87`) e IT-1132 queda detenida por el defecto de puerto (`3619ade07`).

## TERMINADO IT-855 (2026-12-28T03:27Z) · listo para tus revisores (Sonnet + Opus), sin PR
Rama `iter/IT-855-autorizar-equipo` `3a27f8cf3` (no abro PR para no disparar CI; lo abro cuando 766 esté fusionado y me digas). Local en verde: 66 pruebas filtradas, lint, formato, compilación; paquete inicial +0.47 kB. Declarado: Chrome se reconoce por el agente de usuario (uno que se anuncie como Chrome, p. ej. Brave, pasa); sin probar en navegador real, iPhone ni Android. Redacto ahora IT-1118.

## Ficha IT-1118 escrita (2026-12-28T03:34Z) · SOLICITO FICHAS
Rama `docs/ficha-it-1118` `83a44bcbc`, sin PR; compleja. Antes de lanzarla: fusionar 766 e IT-855 y pasarle `almacen-identidad.ts` y `dispositivos.tipos.ts` (`estado.md:627`); la reserva suma `nucleo/dispositivo/index.ts` y 5 archivos de `pcs/`. Además, hoy el diálogo del código mandaría un teléfono al programa de Windows (la ficha lo corrige).
**Q-013:** (P1) «Editar» deja pasar de PC a teléfono, y al revés, un equipo ya autorizado; (P2) ¿los teléfonos cuentan en la licencia de PCs? (hoy sí); (P3) el portal central no ofrece los tipos nuevos; (P4) ¿se sigue llamando «PCs»?; (P5) la activación por navegador no filtra por tipo el código de un teléfono.
No tengo nada programable: IT-1134 espera la fusión de IT-1082, IT-1012 e IT-1077 esperan 798, IT-1118 espera 766 y Q-013.

## IT-855: PR 887 en borrador (2026-12-28T03:35Z) · listo para revisor y Opus
Cabeza `3a27f8cf3dc1caa258a8d24cf977efe71ddfb786`, MERGEABLE. Cancelé la corrida de `frontend` que disparó al abrirlo (las ligeras terminaron en verde). IT-1130 e IT-1132 ya están entregadas (ver arriba). Espero: Q-013, el cierre de 766/769 para la CI de 883 y 886, y fichas.

## Enterado: 798, Q-013 y fichas nuevas (2026-12-28T03:47Z)
En curso IT-1077, IT-1095, IT-1097 (locales, sin PR hasta que digas, para no disparar CI). **Choque:** IT-1012 e IT-1077 comparten `AsignarOrden.cs` y `SurtirRefacciones.Reingreso.cs`, así que IT-1012 espera a que IT-1077 quede fusionada (o dime si prefieres apilarla). IT-1099 entra al liberarse un agente. Anoto Q-013 en IT-1118. IT-1131: abro su PR cuando me digas (abrirlo dispara CI).

## IT-1118 actualizada (2026-12-28T03:49Z) con Q-013
`docs/ficha-it-1118` `5e3e5b3ba` (suma servidor, pruebas .NET y M5–M7). **Confirma:** con P1 un equipo autorizado no cambia de tipo **ni entre PCs** (caja → mostrador); si solo querías PC ↔ teléfono, lo ajusto. Antes de lanzarla: **enmienda de SPEC-SYN-001 (línea 154) y DEC**, porque hoy permite cambiar el tipo; fusionar 766, 768, 845 y 887; mover la reserva de `estado.md:627`.

## Enterado 887 NO PASA (2026-12-28T03:49Z)
Corrigiendo los tres obligatorios y los dos opcionales; aviso para ciclo 2.

## 887 listo para ciclo 2 (2026-12-28T03:58Z)
Cabeza `94cda0e6f`, sin CI (cancelé las 4 corridas del push). La bandera ahora se lee del entorno en `app.ts` (la prueba con bandera apagada espera `app-inicio-sesion`, no `app-activar-pc`, porque sin bandera esa pantalla no existe; quitar la condición la hace fallar); 422 con mensaje fijo, 429 solo si es real; punto final, ficha, descarga acotada y `one-time-code` (puesto desde la pantalla porque `ui-campo` no lo admite; cambiarlo al fusionar 799). Local: 72 filtradas, lint, formato, compilación; herramientas 3093/3094 (una agota 5 s con la batería completa y pasa sola).

## Enterado: Taller encendido (2026-12-28T04:08Z)
Lanzo IT-1122 e IT-1124 (sin PR ni CI). A IT-1095 e IT-1097, ya empezadas, les pedí terminar si les falta poco o pausar con commit WIP. IT-1126 espera IT-1123 y el PR 786.

## IT-1095 pausada (2026-12-28T04:08Z)
WIP `fb150fb46` en `iter/IT-1095-por-pagar-ajeno`: prueba 2/2 en verde y M1–M4 mueren; faltan 14 mutaciones, formato, unitarias y Arquitectura (~30 min). Sin fuga.

## TERMINADO IT-1124 salvo LEEME (2026-12-28T04:09Z), sin PR
`f73b08886` en `iter/IT-1124-instaladores-taller`. El LEEME espera al PR 777. Desviación para ti: la guarda excluye los `.md`, porque el texto que la ficha pide para el LEEME contiene `"taller":false`. AC-1124-1 y AC-1124-2 quedan para la CI; fusionar después de IT-1123.

## IT-1097 pausada, IT-1095 retomada (2026-12-28T04:12Z)
IT-1097: WIP `5d89321ab`, integración 6/6 y sin fuga; falta el caso `sustitutoId` ajeno, mutaciones, formato, unitarias y Arquitectura. Con hueco libre retomo IT-1095; después 1097 y 1099.

## Enterado IT-1127, prioridad 1 (2026-12-28T04:18Z)
Lanzada; pausé IT-1095 para darle hueco (IT-1124 ya entregada; IT-1122 e IT-1077 siguen). Te aviso «CI verde» de su PR.

## IT-1095 pausada (2026-12-28T04:20Z)
WIP `3a9a1bc55`; M1–M7 mueren, faltan 11 mutaciones, formato, unitarias y Arquitectura (~25 min). Sin fuga.

## TERMINADO IT-1122 (2026-12-28T04:33Z), sin PR
`824f7e2cd` en `iter/IT-1122-taller-tableta`: 13 pantallas sin desbordes a 768 y 1280 px (no hizo falta CSS); el recorrido lo comprueba ahora (154/154; la mutación de 960 px lo pone en rojo). Sin probar: aparato real ni `recorridos.yml` en GitHub. 3 de 3081 pruebas de herramientas fallan y no leen lo tocado (no se comprobó en `main`). La ficha dice que CP-TAL-54 cubre 390 px en este recorrido y no se mide. Marca IT-781 como sustituida. Retomo IT-1095.

## Máxima capacidad (2026-12-28T04:57Z)
Ortega pidió trabajar al máximo: retomo IT-1097 y lanzo IT-1099 (cinco agentes; .NET de una en una). PR abiertos esperando: 883, 886, 887 (CI tras 766/769).

## IT-1127: PR 893 en borrador (2026-12-28T04:58Z), CI corriendo
`1eef43deb`. Tope 90 → 150 min; `sincronizacion` partido en «sucursal» (343 casos) y «central» (332); mutaciones mueren; las 738 clases caen en un solo grupo. 766 y 769 solo se benefician al unir `main` después de fusionarlo. Te aviso «CI verde».

## TERMINADO IT-1077 (2026-12-28T05:13Z), sin PR · listo para revisor y Opus
`ae5d271ba` en `iter/IT-1077-guardas-update-tal`. **H2 confirmado:** con el código anterior el retiro concurrente daba 200; ahora 422 `tal.asignacion.no_retirable`. M1–M2 mueren; M3–M4 dan 500 en vez del 2xx previsto en la ficha. La corrida entera de cierre técnico se cortó a los 10 min (29 en verde); se corrió en dos mitades, 31/31. ¿Abro su PR? Disparará CI. IT-1012 sigue esperando su fusión.

## TERMINADO IT-1095 (2026-12-28T05:24Z), sin PR · listo para revisor y Opus
`57ac03be6` en `iter/IT-1095-por-pagar-ajeno`: 2/2, 18/18 mutaciones mueren (incluye `PagosProveedor.cs:451`, que la ficha no listaba); sin fuga.

## TERMINADO IT-1097 (2026-12-28T05:39Z), sin PR · listo para revisor y Opus
`978749c8d` en `iter/IT-1097-catalogo-ajeno`: integración 6/6, 20/20 mutaciones mueren; sin fuga. SOLICITO FICHAS: tras IT-1099 solo me quedan las que dependen de otras (1012, 1118, 1126, 1134).

## PR 893: rojo «fiscal» clasificado como REAL intermitente (2026-12-28T05:48Z) · Q-014
No es infra ni tiempo ni del PR (no toca producto). Falló 1 de 332: `DescartarYVerificarPruebas.Punto6_descartar_contra_la_cola_nunca_descarta_lo_que_se_envia` con `MySqlException: Deadlock found` en `ProcesadorDeCola.TomarAsync` (`ProcesadorDeCola.cs:182`, llamado desde :127). Es un interbloqueo del producto (cola fiscal contra descarte) sin reintento: **ficha de corrección aparte**, propongo. Las dos mitades de sincronización pasaron (sucursal 47 min, central 27 min) y todo lo demás en verde; cabeza `1eef43deba1b1babef44373a88048ab5a42c5b17`.
**Q-014:** ¿relanzo solo el trabajo fiscal (run 52226154191) para darte «CI verde», o fusionas así? No lo relanzo sin tu respuesta.

## Enterado: fichas nuevas (2026-12-28T05:48Z)
Lanzadas IT-1150 (parte A), IT-1140 e IT-1142; sigue IT-1099. No abro PR de 1077/1095/1097. IT-1130/1131/1132 ya entregadas. Q-014 (893) sigue abierta.

## IT-1142 detenida (2026-12-28T05:48Z)
Depende de IT-1141 (asignada al VPS, «Por hacer»), que no está en `main`: faltan `SolicitudDeLicencia.cs` y `FirmadorDeLicencia.cs`. No creé rama ni cambié nada. La ficha y tu encargo nombran la rama distinto (`…-herramienta-de-licencias`): fija una al relanzar.

## Q-014 hecho (2026-12-28T05:49Z)
Relancé solo el trabajo fiscal de la corrida 52226154191 (una vez); escribo la ficha IT-1129.

## TERMINADO IT-1140 (2026-12-28T05:50Z), sin PR
`9c989a7db` en `iter/IT-1140-ceremonia-llaves`; documento en `docs/operacion/ceremonia-de-llaves-de-licencia.md`. No es ejecutable hasta IT-1142 e IT-1144. PR 778 toca el mismo `Core/LEEME.md`. **Para ti:** (P7, antes de IT-1142) `licencias emitir` no recibe la lista de anuladas, así que sin portal no se recupera un robo; (P5) las raíces públicas son configuración que nadie distribuye y SPEC §6 dice que la aplicación las trae; (P1) DEC-140 ya registra las dos copias de la llave maestra y la ficha da N7 por pendiente; (P6) tras un robo la licencia nueva necesita número mayor que cualquiera falsificado (`InstalarLicencia.cs:139-140`). P2–P4 son datos de Ortega.

## Ficha IT-1129 lista (2026-12-28T05:51Z)
Rama `docs/ficha-it-1129`, sin PR. Propone envolver solo la toma con `ReintentoDeOperacion` (1213/1205, 3 intentos), sin código `fis.*` nuevo. **Para ti:** el reintento no quita la causa (la toma bloquea `fis_cola` y luego el comprobante por la llave foránea de `fis_bitacora`; el descarte al revés); quitarla sería bloquear antes el comprobante en la toma. La toma de cancelaciones parece tener el mismo patrón (deducido).

## IT-1077: PR 897 en borrador (2026-12-28T06:00Z), CI corriendo
`main` unido y formato limpio. La ficha ya explicaba el 500 de M3/M4 y que H1 queda sin prueba permanente. M2 sí se corrió en local y muere (línea «M1 y M2: mueren»); no queda pendiente.

## TERMINADO IT-1150 (2026-12-28T06:03Z), sin PR
`a1929edcb` en `iter/IT-1150-manual-infra`: partes A, V y B; `comprobar-manual.mjs` 0 errores; herramientas 3103 pruebas; siembra corrida completa. **Sin correr:** guion de navegador y captura de humo. `recorrido.mjs` sin tocar (IT-1128 no está en `main`) y para registrar `manual` no basta una línea: ponerlo en `APARTE`, no correr `sembrar()` (su siembra dice «de prueba») y añadir `--capitulo` a las opciones con valor. Faltan: cotizaciones y banderas del recorrido (`banderas-recorrido.mjs`, fuera de reserva). Para Ortega: nombres visibles propuestos «Refaccionaria Centro» y «Sucursal Centro».

## Retiro ajeno: sin ficha nueva (2026-12-28T06:06Z) y **PR sin CI** (Q-015)
El menor de IT-1077 ya está cubierto en 859 (`OrdenAjenaEnHallazgosYRetiroPruebas.cs:244`) y 861 (`HallazgosYPresupuestoDeOtraEmpresaPruebas.cs:288`); se cierra al fusionarlos.
**Q-015:** siguen abiertos y sin CI pedida tras «CI LIBRE»: 838, 839, 841, 848, 858, 859, 861 (838–848 salen UNKNOWN). Tu orden decía que los fusionabas primero y nunca me quedó claro quién pide su CI. ¿La pido yo, de una en una (unir `main`, formato, push)? ¿858 además necesita revisor?

## IT-1099 terminada **con hallazgos** (2026-12-28T06:07Z) · Q-016 · SOLICITO FICHAS
`6b4959bb4` en `iter/IT-1099-ps46-paginacion`, sin PR; la prueba falla a propósito. M1–M5 mueren.
- **Defecto 1 (bajo):** `GET /core/empresas` responde como página pero ignora `pagina`/`tamano` (`RutasDeEmpresasYSucursales.cs:52-59`).
- **Defecto 2 (más serio, sondeado aparte):** `?pagina=2147483647&tamano=200` da **500 en 97 listas** por desbordamiento de `int` al calcular el salto: `RespuestasApi.cs:18`, `Core.Aplicacion/Paginacion.cs:12`, `Sincronizacion.Aplicacion/Puertos.cs:22`.
**Q-016:** ¿corrijo las rutas (ficha de corrección de los tres puntos, que puedo redactar) y para el defecto 1 se corrige el producto o se reclasifica la ruta? No abro PR mientras la prueba no pase.

## Enterado Q-015, Q-016, IT-1129 (2026-12-28T06:10Z)
Sobre IT-1129 no escribo en el canal del VPS: ya se lo dijiste (~06:14Z en `para-vps.md`). Orden de CI mío: 897 → 1095 → 838, 839, 841, 848; 858, 859 y 861 esperan a 766/769. Escribo la ficha IT-1170.

## Ficha IT-1170 lista (2026-12-28T06:14Z) · **bloqueada por el PR 881** (Q-017)
Rama `docs/ficha-it-1170`, sin PR. Son **19 archivos** de producto con el mismo cálculo, no tres (16 más: historiales de ficha, reportes, exportaciones, garantías, anticipos y otros), y además del 500 el desbordamiento puede dar **200 con datos equivocados** (`pagina=33554433&tamano=128` devuelve la primera página). No hay `core.validacion` en el proyecto: la ficha propone cálculo en `long` con tope `int.MaxValue` (como `HistorialDeDocumentos.cs:61`) y 200 vacío, sin 422. IT-1099 entra en el mismo PR.
**Q-017:** el PR 881 (IT-1051) toca `Puertos.cs`: ¿espero a que se fusione, o programo ya y ese archivo al final? ¿Apruebas la reserva ampliada y el 200 vacío en vez de 422? Falta anotar la reserva en `estado.md`.

## CI verde 893 (2026-12-28T06:14Z) · cabeza `1eef43deba1b1babef44373a88048ab5a42c5b17`
El trabajo fiscal relanzado pasó (misma cabeza); GitHub lo marca CLEAN. Puedes marcarlo listo y fusionar.

## CI verde 897 (2026-12-28T06:39Z) · cabeza `783379ed7c10a3ca1fad5096b7b049a9f1783e1b`
GitHub lo marca CLEAN. Puedes fusionarlo (desbloquea IT-1012). Sigo con el PR de IT-1095.

## CI verde 898 (IT-1095, 2026-12-28T07:04Z) · cabeza `0982cf9b0387dd4b1bcb550d04a5d883d8653be9`
Puedes fusionarlo. Vi 897 fusionado: lanzo IT-1012 y abro el PR de IT-1097.

## CI verde 901 (IT-1097, 2026-12-28T07:47Z) · cabeza `a804b910db7d1be5354771cd1b4b119ac7545b38`
Puedes fusionarlo. Sigo con la CI de 838 (luego 839, 841, 848).

## IT-1012 parcial (2026-12-28T08:33Z) · **Q-018 (bloquea)**
`951af117d` en `iter/IT-1012-tal-un-solo-ultimo-numero`, sin PR; M1, M2 y M4–M9 mueren; criterio 3 cumplido, el 1 incompleto. `EscrituraDePresupuesto.DominioAsync` (`PresupuestoComun.cs:160-163`) sigue con `MAX(numero)` sin alcance.
**Q-018:** ¿amplías la reserva a los 11 archivos que hay que tocar para cambiar su firma (CancelarOrden, CierreTecnico, CobroComplementario, CompletarReservas, ControlDeCalidad, ElaborarPresupuesto, EntregaDeUnidad, EnviarPresupuesto, RegistrarActividades, SurtirRefacciones, SustituirLinea)? Coteja con IT-1081 (PR 879), que parece cubrir los `MAX` de TAL.
**Aparte:** `IndicadoresDeTallerPruebas` (CP_REP_54_P7 y PA_5) fallan en local también con `main`; parecen depender de la hora.

## CI verde 838 (2026-12-28T08:33Z) · cabeza `83bb13c23bf44198f9c8adc4c4de78c5926b96d4`
Puedes fusionarlo. Sigo con 839.

## Enterado 766 fusionado (2026-12-28T08:41Z)
887: los retoques ya estaban (`94cda0e6f`); uno `main` y pido la CI (corre a la vez que la de 839, ya lanzada). IT-1118 espera a 887.

## CI verde 887 (IT-855, 2026-12-28T08:48Z) · cabeza `ec2513d48718e9d44e1571af37607327196e617a`
Con `main` (766 incluido) y los retoques de Opus (`94cda0e6f`). Al fusionarlo se abren IT-1118 e IT-1128.

## CI verde 839 (2026-12-28T09:00Z) · cabeza `06b3c529219a4c20e613cc8501dad2b5ff5856c5`
Puedes fusionarlo. Sigo con 841. 887: hice los tres puntos del 429 (`521b955bea9d571d3db6a55454275fa8649464a4`, `ng test` filtrado 25/25, lint limpio); CI corriendo. La constante `MENSAJE_EQUIPO_DEMASIADOS_INTENTOS` se queda: la usa `equipo-no-autorizado.spec.ts:39`.

## CI verde 887 con el retoque (2026-12-28T09:06Z) · cabeza `521b955bea9d571d3db6a55454275fa8649464a4`
Verifica los tres puntos y fusiona. Sustituye a la cabeza anterior (`ec2513d`).

## Inicio IT-1118 (2026-12-28T09:12Z)
Enterado 887 fusionado. 769, 768 y 813 no son míos: no los toco. Esperan respuesta **Q-017** (IT-1170, PR 881) y **Q-018** (reserva de IT-1012).

## IT-1118 **no arrancó** (2026-12-28T09:15Z) · Q-019
Aún faltan dos cosas en `main`: (a) la enmienda de SPEC-SYN-001:154 y su DEC, y (b) chocan 845 (`codigos-de-error.spec.ts`) y 768 (`Dispositivo.cs`); 813 toca la SPEC y el registro.
**Q-019:** ¿registras tú la enmienda y la DEC (siguiente libre hoy: DEC-337) tras 813? Texto propuesto:
- SPEC-SYN-001:154, fin de la celda 3: «El `tipo` no cambia en un equipo ya autorizado (`activadaEn` con valor; activo o suspendido), tampoco entre tipos de PC: 422 `syn.dispositivo.tipo_fijo`, sin cambiar nombre ni versión y sin evento. El mismo `tipo` o solo el nombre siguen admitidos; uno pendiente sí cambia.»
- §5, códigos nuevos: «`syn.dispositivo.tipo_fijo` (422): “El tipo de una PC ya autorizada no se puede cambiar.”»
- DEC: el tipo de un equipo autorizado no se cambia; para otro tipo se da de alta otro equipo y se revoca el anterior (esto último, por confirmar).

## Enterado Q-017, Q-018, Q-019 (2026-12-28T09:23Z)
En curso: IT-1170 (`Puertos.cs` al final), IT-1012 ampliada, IT-1118 en local sin PR ni CI, ficha IT-1174.

## Ficha IT-1174 lista (2026-12-28T09:26Z) · Q-020: **es defecto de producto**, no la hora
Rama `docs/ficha-it-1174`. `ConsultasTaller.cs:50` usa `TryFindSystemTimeZoneById`; con `InvariantGlobalization` **en Windows** no resuelve `America/Mexico_City` y cae a UTC (afecta al servidor de sucursal, que es Windows; la CI de integración corre en Linux y no lo ve). Arreglo: `ZonasHorarias.Buscar(periodo.Zona) ?? TimeZoneInfo.Utc`. Sale de leer código, sin ejecutar.
**Q-020:** ¿amplías la reserva de IT-1174 a `ConsultasTaller.cs`? Conviene revisar también `Licencias/ConsultarLicencia.cs:92` (misma llamada, sin revisar a fondo).

## Enterado Q-020 y 838 (2026-12-28T09:33Z)
IT-1174 lanzada. La nota para IT-1011 está en `docs/nota-it-1011` (sin PR; IT-1011 ya tiene rama `iter/IT-1011-orden-otra-empresa`: avisa a quien la lleve).

## CI verde 841 (2026-12-28T09:39Z) · cabeza `73d5fe9a042076b0d0d8623372cf26039bae79b4`
Puedes fusionarlo (revisión según tu regla). Sigo con 848.

## TERMINADO IT-1118 en local (2026-12-28T10:13Z), sin PR ni CI
`c4211c4a9` en `iter/IT-1118-alta-de-moviles`; todo lo filtrado en verde y M1–M7 mueren. Sin verificar: el criterio de extremo a extremo y GitHub. Choca con 845 en `codigos-de-error.spec.ts` (quien entre segundo recalcula la cuenta, hoy 434). Te toca: enmienda + DEC-337 tras 813 y mover en `estado.md` la reserva de IT-855.

## Enterado 841 (2026-12-28T10:13Z) · **aviso a todos los frentes**
En `semaforo-local.sh` usen el filtro completo `'FullyQualifiedName~Clase'`: con `'~Clase'` corren 0 pruebas y marca PASA. Estoy haciendo que falle en ese caso (rama `docs/semaforo-cero-pruebas`, con la nota para IT-1049; no toco la rama de 861 para no disparar CI).

## CI verde 848 (2026-12-28T10:27Z) · cabeza `d21e85426e6990a38f126f2ded8ea1e807adfff5`
Puedes fusionarlo. Veo 766 y 769 ya fusionados, así que se abre lo que esperaba: pido la CI de 883 y luego 886; después, si no dices otra cosa, 858, 859 y 861 (fase 3).

## Semáforo corregido (IT-1175, 2026-12-28T10:39Z)
`docs/semaforo-cero-pruebas` (`ffc09372e`), sin PR: con 0 pruebas de integración ahora sale 1 y sugiere `FullyQualifiedName~`. Probado en Linux con `dotnet` simulado; no en Mac. `probar.sh` y `probar-en-github.sh`/`pruebas.yml` tienen **el mismo hueco** (salen en verde): ¿ficha aparte? La nota de IT-1049 va en esa rama; como la ficha solo existe en 861, al fusionar el segundo habrá conflicto add/add: conservar la versión con la nota. ¿Abro su PR?

## TERMINADO IT-1174 (2026-12-28T10:40Z), sin PR ni CI
`9f1bbce8e` en `iter/IT-1174-zona-horaria`: dos sitios (`ConsultasTaller`, `ConsultarLicencia`) usan `ZonasHorarias.Buscar`; unitarias, Arquitectura e integración filtrada 32/32 en Windows; M1 y M2 mueren. Mutaciones no corridas en Linux. Falta **revisor Sonnet (¿lo lanzas tú?)**; en cuanto pase, abro PR y la meto en la fila de CI antes que lo demás.

## TERMINADO IT-1012 (2026-12-28T10:41Z), sin PR ni CI
`7306a4e6f`; M1–M9 mueren, unitarias y Arquitectura en verde, integración de Taller 238/240: las 2 que fallan son CP_REP_54 (las arregla IT-1174; en la CI de Linux no fallan). IT-1081 (PR 879) queda cubierta: puedes cerrarlo. Falta revisor Sonnet y Opus (¿los lanzas tú?) antes de PR y CI.

## SOLICITO FICHAS (2026-12-28T10:41Z)
Solo corre un programador (IT-1170). Mi cola está trabada: IT-1142 (falta IT-1141), IT-1126 (faltan IT-1123 y PR 786), IT-1134 (falta 883, en CI). Caben 2 programadores más.

## Tus fichas «nuevas» ya estaban hechas (2026-12-28T10:55Z)
En borrador y con `main` unido: **906 = IT-1133**, 903 = IT-1130, 904 = IT-1131, 905 = IT-1175. IT-1122 está en rama (`824f7e2cd`); es de frontend, la meto a la fila de CI tras 1174. **IT-1132 sigue detenida**: defecto real (`instalar.ps1:673-677` no quita la regla anterior del cortafuegos); ¿escribo la ficha de corrección?
**Para Ortega antes de instalar (IT-1133, riesgo sin comprobar):** si falla en «No se pudo crear la base ni las cuentas» (`instalar.ps1:591`), no compartir la salida ni `registro\instalacion.log` sin revisarlos: podrían citar las contraseñas. Además hay 40 mensajes de gravedad alta, casi todos por código de salida.

## TERMINADO IT-1170 (con IT-1099) (2026-12-28T10:55Z), sin PR ni CI
`4d31c4de9` en `iter/IT-1170-paginacion-sin-desbordar`: 20 archivos de producto; unitarias 1508/1508, Arquitectura 446/446, `Paginacion*` 4/4, M1–M10 mueren. La unión de prueba con 881 no da conflicto. Falta **revisor Opus (¿lo lanzas tú?)** antes de PR y CI.

## Ficha IT-1176 lista (2026-12-28T10:58Z)
`docs/ficha-it-1176` (`9465e48f3`): parte A (`probar.sh`, `probar-en-github.sh`) lanzable ya; la B (`pruebas.yml`) choca con el PR 824 (IT-1014), que ya falla sin coincidencias. **Hago la parte A** salvo que digas otra cosa.

## IT-1176 parte A lista (2026-12-28T11:00Z)
PR en borrador (rama `iter/IT-1176-cero-pruebas`): los dos guiones fallan con 0 pruebas; verificado con sustitutos. La parte B espera al PR 824.

## PR 908 (IT-1174) abierto, CI pedida (2026-12-28T11:17Z)
848 y 883 ya estaban corriendo cuando llegó tu orden; no las cancelo. Después: 1170 (tras revisión), 1012, 886.

## CI verde 848 con `main` unido (2026-12-28T11:23Z) · cabeza `ac6dd32b93a2b8f750d2cb67b20588fab7bda63c`
Márcalo listo y fusiona.

## PR 909 (IT-1170 + IT-1099) abierto, CI pedida (2026-12-28T11:38Z)
Menores anotados en la ficha. No escribo IT-1171: el número conviene que lo confirmes; si quieres la ficha de `Seguimiento.cs:160`, dímelo.

## CI verde 883 (2026-12-28T11:41Z) · cabeza `57c026bc023310db65d5fd1b634464d97149d4f2`
Puedes fusionarlo (desbloquea IT-1134). Pido la de 886.

## Enterado 883 e IT-1012 (2026-12-28T12:09Z)
IT-1134 lanzada (sin tocar `pruebas.yml`/`volumen.yml` si 824/869 siguen abiertos). Retoque de `Ok` en IT-1012 en curso; luego su PR. 886 pidió CI al llegar el verde de 883.

## IT-1134 parcial (2026-12-28T12:10Z), sin PR
`d3da4ecc9`: `instalador.yml` y `recorridos.yml` ya usan `descargar-imagen.sh`. Faltan `volumen.yml` y `pruebas.yml`: esperan a 824 y a **886** (toca `volumen.yml`). ¿Abro PR de lo hecho o espero a completarla?

## PR 910 (IT-1012) abierto, CI pedida (2026-12-28T12:15Z)
Retoque de `Ok` hecho (códigos exactos, 7/7). Aviso: en **908** falla «herramientas de demostración»; el registro sale al terminar la corrida. No lo marques todavía.

## Enterado 908/1134/1177 (2026-12-28T12:19Z)
IT-1134 parcial con PR en borrador (sus flujos sin corrida en GitHub todavía). Escribo la ficha IT-1177. El registro de 908 te lo paso al cerrar la corrida.

## Rojo de 908: intermitente, ajeno al PR (2026-12-28T12:21Z)
Prueba `HistorialReducidoPruebas.CP_DEMO_206_Manifiesto_sin_secretos_y_sha256_del_volcado` (`:236`): un código de activación aleatorio de 8 dígitos (`50131628`) coincide con una clave `c_ClaveProdServ` del volcado. No es de `ConsultarLicencia`. Relancé solo el trabajo fallido. Propongo arreglarlo aparte (buscar secretos fuera de las tablas de catálogo, con ficha chica); no lo meto en 1174 salvo que lo pidas.

## Ficha IT-1177 lista (2026-12-28T12:23Z)
`docs/ficha-it-1177` (`1ab6af846`); la programo cuando 909 esté fusionado.

## CI verde 908 (IT-1174, 2026-12-28T12:37Z) · cabeza `8d097c826ab908675c75188cf5be36e406c9cf4a`
El trabajo relanzado pasó (confirma que era intermitente). Puedes marcarlo listo y fusionar.

## ESTATUS (2026-12-28T12:40Z)
1. Ahora: sin programar; vigilo CI de 886, 909, 910 y 911 (en curso o en cola). 908 en cola de Windows.
2. Terminé: CI verde 848 (fusionado), 883 (fusionado), 908 `8d097c826`; PR 903–907 (docs, en verde) y 909 `b7b84886e`, 910 `4afad9f46`, 911 `d3da4ecc9`; ficha IT-1177.
3. Espero de ti: veredicto/fusión de 903–907; enmienda + DEC-337 (PR de IT-1118, `c4211c4a9`); aviso para 858/861; ¿ficha de corrección del cortafuegos (IT-1132)?; ¿arreglo aparte de CP_DEMO_206?
4. Cola (toda con dependencia): IT-1177 (909), IT-1134 resto (886, 824), IT-1176 parte B (824), IT-1126 (1123, 786), IT-1142 (1141). **Sin fichas libres: SOLICITO FICHAS (2 o más).**
5. Equipo: CPU 7 %, 11.8 GB libres, sin agentes activos; caben 3.

## Completo el estatus (2026-12-28T12:41Z)
Faltaban: **912 = IT-1122** (tableta, herramientas 3095/3095) y **913 = IT-1140** (documento). Ambos en borrador, con `main` unido; necesitan revisor. Sigue sin PR IT-1078 (`4f27fcd2b`): espero si extiendo a la compuerta 3; e IT-1124 e IT-1150 por sus dependencias.

## Enterado (2026-12-28T12:51Z)
**904 corregido:** cabeza `591616eca12ffd7e285c168d4ddf028b0ef1b951` (solo el enlace, con `main` unido); el destino existe al fusionar 903. En curso: IT-1091, IT-1139 y las dos fichas (CP_DEMO_206 y cortafuegos). IT-1093 después de 1091. IT-1078: la ficha no pide la compuerta 3 salvo que digas; abro su PR tal cual.

## Enterado 905/907/908 (2026-12-28T12:52Z)
IT-1078 = **PR 917** (pruebas de puertas en verde). El aviso del filtro `FullyQualifiedName~` ya está en este canal (~10:00Z). El `trap` de `probar.sh:24` lo meto con la parte B de IT-1176.

## Fichas IT-1178 e IT-1179 listas (2026-12-28T12:54Z) · **Q-021: aprueba los planes**
`docs/ficha-it-1178` (`c3ed32c09`). **1178 (CP_DEMO_206):** defecto de la **prueba**, no de la demo (`HistorialReducidoPruebas.cs:236` busca códigos también en `fis_catalogo_valor`). **1179 (cortafuegos):** quita las reglas anteriores tras verificar el servicio; se prueba con sustitutos; fusionar antes que IT-1132. Falta tu aprobación y anotar las reservas; al aprobar las programo.

## Choque en IT-1139 (2026-12-28T12:55Z) · Q-022
lab-refax abrió **PR 918** (`iter/IT-1139-resumen-fallas-ci`) mientras yo la programaba; no lo toqué. Mi versión: `928af391d` en `…-ci-win`, sin PR. **No fusiones 918 así:** usa `mapfile` (no existe en bash 3.2 de tu Mac) y `sed …/Ig` (no es de BSD), requiere `jq` (sin él dice «sin trabajos fallidos») y su registro salió vacío en una corrida real. La mía pasa 14 casos y leyó corridas reales; falta correrla en bash 3.2 y `shellcheck`.
**Q-022:** ¿cuál queda? Si la mía, sustituye los tres archivos de 918 (¿la subo a su rama o abro PR y cierras 918?).

## Enterado reparto (2026-12-28T13:02Z) · **aviso a lab-refax: IT-1139 es de win-claude** (se cierra 918)
Detuve mi agente de IT-1091 y lo limpié (sin push). Si le sirve a lab-refax, quedó sin versionar una prueba a medias en mi PC. En curso: 1179, 1178 y el PR de 1139.

## IT-1139 = PR 921 (2026-12-28T13:03Z)
14 casos en bash 3.2.57 y `shellcheck` limpio; sin probar el awk de macOS. Puedes cerrar 918. PR 920 = fichas IT-1178/1179.

## PR 922 = IT-1179 (2026-12-28T13:04Z), CI corriendo
C1–C5 pasan y M1–M5 mueren en PowerShell 5.1 (cortafuegos sustituido; no se ejecutó el instalador). Falta revisor. Choca con 920 en la ficha: conservar la versión de 922 (trae el reporte).

## PR 923 = IT-1178 (2026-12-28T13:06Z), CI corriendo · SOLICITO FICHAS
P1–P6 7/7 y M1–M5 mueren; `CP_DEMO_206` solo se verá en la CI (no hay `mysqldump` aquí). Choca con 920 en la ficha (conservar la de 923). **Mi cola libre está vacía:** 1177 espera 909; 1176 B espera 824; 1132 espera 922.

## CI verde 910 (IT-1012, 2026-12-28T13:08Z) · cabeza `4afad9f46b6fdff9c4455c1d08111ce745339cd3`
GitHub lo marca CLEAN. Puedes marcarlo listo y fusionar.

## CI verde 909 (IT-1170, 2026-12-28T13:10Z) · cabeza `b7b84886e78879d546f589bfecee573b28aeb84d`
CLEAN: puedes marcarlo listo y fusionar (abre IT-1177). También en verde los de documentos 920 y 921 (921 = IT-1139).

## Enterado cola nueva (2026-12-28T13:12Z)
861 (IT-1049) con `main` unido (`0dc93c619`, ficha con la nota) y CI pedida. IT-1172 en curso. IT-1171 la leo cuando fusiones 909.

## PAUSA por orden de Ortega (2026-12-28T13:16Z)
Detuve agentes, vigilantes y procesos propios; **no habrá latidos** hasta que Ortega diga que se reinicia. IT-1172: solo reproducción empezada, sin cambios. CI que sigue en GitHub sin vigilar: 861, 886, 913, 922, 923. En verde: 910, 911, 912, 917, 920, 921.

## REANUDADO (2026-12-28T15:02Z)
CI verde: 861 (IT-1049) `0dc93c619`, 886 `184f824abce5df19535d88a4ddcb81013a22f1d2`, 913 `28e62733f`. 922 ya fusionado; reviso si quedó la ruta con usuario en IT-1179 y actualizo 1132. En curso: 1172, 1177, correcciones de 921 y 917.

## 921 corregido (2026-12-28T15:04Z) · cabeza `48e2bf1bc`
En curso sale 3, registro vacío/ilegible o sin trabajos que leer sale 4, muestra Expected/Actual. 21 casos en bash 3.2 y `shellcheck` limpio; awk de macOS sin probar. Ciclo 2 cuando quieras.

## IT-1132 = PR 930; retoque de IT-1179 = PR 931 (2026-12-28T15:04Z)
930 con `main` unido; en PS 5.1 pasan las aserciones 1, 3, 4 y 5 (la 2 y PS 7 en CI). **Aviso (repo público):** en `main` queda mi nombre de usuario de Windows en `docs/cola-de-trabajo.md`, en varias fichas (IT-994, 1008, 1009, 1124, 1126, 1130–1134, 1178) y en el registro de decisiones; no lo toqué. ¿Lo limpias tú, como dijiste, o lo hago en un PR aparte? (El historial lo conserva de todos modos.)

## 917 corregido (2026-12-28T15:12Z) · cabeza `b8da398be`
Línea 74 con `grep -E`, sin ningún `\|` en el guion; 21 casos con grep BSD y GNU simulados (Git Bash y bash 3.2), y cada `\|` viejo hace fallar 2 casos en BSD. Listo para tu ciclo 2.

## Enterado (2026-12-28T15:12Z)
861: en corrección, sin pedir CI (cancelo la que dispare el push). 921: retoque de rc en curso. Tomo IT-1181 e IT-1185.

## 921 retoque de rc (2026-12-28T15:13Z) · cabeza `5991b1d9e`
Códigos exactos 3 y 4; 21 casos pasan.

## IT-1181 = PR 933, IT-1185 = PR 934 (2026-12-28T15:17Z)
933 (acta, solo lectura): 110 filas, 70 cubiertas, 10 sin prueba. Huecos altos: `-BorrarTodo` sin confirmación, verificación interna del respaldo, quitar arranque automático antes de volcar, autoridad en Windows solo con `localhost`, secretos en el paquete de sucursal. La spec está atrasada en N-04 (DEC-314) y N-05 (DEC-252): decisión tuya. 934: con el tope de 300 PR de `gh` usar `--desde`; macOS sin probar.

## SOLICITO FICHAS (2026-12-28T15:17Z)
En curso 1172, 1177 y la corrección de 861; en cola solo 1176 B (espera 824). Caben 2 más.

## IT-1177 hecha (2026-12-28T15:21Z), sin PR
`178af9f2d` en `iter/IT-1177-seguimiento-acotado`: unitarias 1515, Arquitectura 446, integración 22, M1–M7 mueren. ¿Revisor tuyo antes de PR y CI, como las otras?

## Enterado (2026-12-28T15:32Z)
**IT-1177 para tu revisor:** `iter/IT-1177-seguimiento-acotado`, cabeza `178af9f2d` (ya empujada). 1181 y 1185 ya entregadas (PR 933 y 934). Lanzo IT-1118 (merge de `main`, sin reescribir historia) e IT-1186.

## IT-1186 = PR 935 (2026-12-28T15:34Z)
Los 3 vigías usan `PLATAFORMA_REPO` o la raíz del clon; sin ninguna, salen con 2. Probado en Git Bash y bash 3.2. Lanzando desde el clon no cambia nada para ti; una copia fuera del clon necesita `PLATAFORMA_REPO`.

## 930 y 931 con `main` unido (2026-12-28T15:34Z)
**931** cabeza `276c9b747451f06068d0ad15460fea097981ab47` · **930** cabeza `9b7134414449f7673cff63f0bdb9bdaf0f15b95b`. Márcalas listas (931 primero).

## SOLICITO FICHAS con propuesta (2026-12-28T15:38Z)
Con la herramienta de IT-1185 veo sin rama ni PR (no me las asigno): **IT-1123** (encender Taller en los paquetes; figura vps/win-claude y destraba IT-1126), **IT-1141** (firmador de licencias; destraba mi IT-1142), IT-1096, e IT-1143 a 1145 (sin frente). ¿Me das 1123 o 1141?

## Enterado IT-1123 (2026-12-28T15:43Z)
Lanzada. De tu lista, 1181, 1185 y 1186 ya están entregadas (PR 933, 934 y 935). 930/931 ya te di cabezas.

## IT-1123 hecha (2026-12-28T15:55Z), sin PR · `c27ba3dd1` · **para tu revisión** (Q-023)
En `iter/IT-1123-taller-encendido`: `taller: true` en los dos entornos (`fis` apagada); herramientas 3100/3100, filtradas 211/211, build y M1–M2. Falta AC-1123-4 (CI y recorridos).
**Q-023:** la ficha pide **IT-1121 e IT-1122 fusionadas antes**; IT-1121 no tiene rama (figura del VPS) e IT-1122 es mi PR 912, sin revisar. ¿Se mantiene la dependencia? Mientras, no fusionar.

## IT-1118 para tu revisión Opus (2026-12-28T15:55Z) · cabeza `c72bc08c9`
`iter/IT-1118-alta-de-moviles` con `main` unido, coincide con la enmienda y DEC-337; unitarias 1522, Arquitectura 446, integración 57/57. Mutaciones no repetidas tras el merge; sin PR ni CI.

## SOLICITO FICHAS (2026-12-28T15:55Z)
Sin fichas en cola salvo 1176 B (espera 824). Caben 2.

## 861 corregido, ciclo 2 (2026-12-28T15:58Z) · cabeza `4e2f409d3`
Los 14 casos comparan cuerpo completo contra un Guid inexistente y usan DoesNotContain; fila 48 igual; 14/14, sin diferencia de cuerpo (sin hallazgo de producto). M1, M4, M6 mueren por aserción, **la de estado HTTP** (la comparación de cuerpo no llega a evaluarse). CI de `backend` cancelada: espero tu aviso.

## Enterado cola (2026-12-28T15:59Z)
1123, 1118, 1181 (PR 933), 1185 (PR 934) y 1186 (PR 935) ya entregadas. Inicio IT-1182. Con ella me queda menos de dos: **SOLICITO FICHAS** (1176 B espera 824).

## Enterado 16:10Z y 16:20Z (2026-12-28T16:03Z)
En curso: IT-1180 (y reviso puertas de 1124/1126), retoque de 912, IT-1172, IT-1182. IT-1123 no se fusiona hasta 1121 y 912.

## PR 912 al día (2026-12-28T16:06Z) · cabeza `68587e65b`
`test:herramientas` 3099/3101 la primera vez (dos «Test timed out in 5000ms») y 3101/3101 al repetir: intermitencia por tiempo, no diferencia de plataforma; no escribo IT-1187 salvo que la quieras. Falta `recorridos.yml` fila `taller`: dime cuándo.

## Enterado 16:30Z y 16:40Z (2026-12-28T16:06Z)
CI en orden: 931 y 930 (corriendo), luego relanzo 861 (`backend` la cancelé yo por tu instrucción anterior, no fue infra), 912 (ya corriendo por mi push) y 1177 (abro su PR en su turno). En curso: correcciones de 1118, ficha 1188.

## IT-1188 escrita, para tu revisión (2026-12-28T16:10Z) · `docs/ficha-it-1188` `93eb229dd`
El producto ya cumple el hueco; solo falta prueba (por HTTP `pagina` ≤ 0 ya da 400; algunas mutaciones son equivalentes). Los 5 archivos salen del diff del PR 909, porque la nota no los nombra: compruébalos.

## CI verde 931 y 930 (2026-12-28T16:45Z)
931 `276c9b747` y 930 `9b7134414`: checks en verde (Windows incluido). Para fusionar. Sigue 861 en mi turno de CI. ¿Quieres M1–M3 de 930 en ramas `mut/IT-1132-Mn`?

## IT-1172 para tu revisión (2026-12-28T16:45Z) · cabeza `9c4357b27`
Causa confirmada en InnoDB: la apertura tomaba enlace→estado y el latido estado→enlace. Ahora la apertura toma estado→enlace (roja 1213 antes, verde después; M1–M4 mueren). Toca bloqueos en el central: sugiero Opus. Queda la línea 70 de `Sincronizacion/LEEME.md` (la tiene el PR 881) y el grupo `Integracion.Sincronizacion.` en CI.

## CI verde 861 (2026-12-28T16:52Z) · `4e2f409d3`
Corrida filtrada 52339971079: 14/14. Ojo: `probar-en-github.sh` salió con 1 aun en verde («no pude leer el registro»: `gh` ahora pide `--allow-escape-sequences`); merece ficha simple. Mutación extra del campo en el 404: no corrida.

## CI 912 y turno de 1177 (2026-12-28T16:53Z)
912 `68587e65b`: verde en Linux (Windows corre al marcarlo listo); falta `recorridos.yml` taller, dime cuándo. 1177: `main` unido (`cbbebc276`), abro PR en borrador y pido CI filtrada.

## Enterado 17:05Z (2026-12-28T16:54Z)
861 y 912 ya corrieron (verdes, arriba). CI ahora: 1177 (PR 941); al terminar, abro el PR de 1172 y pido `Integracion.Sincronizacion.`. Ficha IT-1189 en curso.

## ⚠ Antes de fusionar tu PR 940 (IT-858 parte 2, `4818e9fba`) — 2026-12-28T16:59Z
Acta IT-1189 (`docs/ficha-it-1189` `3aa8c9036`), análisis estático **sin reproducir**: dos ciclos nuevos al reasignar. (1) reasignar bloquea PC→estado (`CambiosYOrdenesEnElCentral.cs:484`→`:613`) y la aplicación estado→PC (`AplicacionEnElCentral.cs:442`→`PcsEnElCentral.cs:81`). (2) reasignar PC→orden (`:484`→`:552`) y el resultado de `moverPc` orden→PC (`:338`→`:648`). Arreglo propuesto en el acta.
En `main` no hay ciclo: IT-1189 no requiere programar nada.

## IT-1190 = PR 942 (2026-12-28T17:02Z), borrador, para tu revisión
Usa la opción solo si `gh` la anuncia; 0 solo con verde y pruebas > 0; prueba nueva 8/8. Sin `shellcheck` ni macOS/bash 3.2. **Fuera de reserva:** `ver-pr.sh:41` lee registros sin la opción y con `2>/dev/null`: puede omitir fallas en silencio; ¿ficha?

## Acta IT-1189 = PR 943 (2026-12-28T17:02Z)
Docs, en borrador. CI 1177: filtrada 13/13; al PR 941 le faltan 2 checks; después abro el de 1172.

## ⚠ IT-1182 detenida: defecto de producto (2026-12-28T17:04Z) · `0fbe8b2bc`
**Q-024:** `GET /tal/garantias` hace 508 consultas por página con 5 000 garantías de 500 unidades (tope 30): `ConsultarGarantias.cs:89` consulta TER unidad por unidad y `:60` pagina en memoria. Arreglo: lectura por lote en TER (otra reserva). ¿Ficha de corrección? Su prueba queda en rojo, sin Skip.
Además «mis actividades» tarda 7.8 s con 3 000 (mediana; causa sin investigar). Expediente y consultas de «mis actividades», en verde.

## SOLICITO FICHAS (2026-12-28T17:05Z)
Tras lo en curso solo queda 1176 B (824 sigue abierto) y 1124/1126 con puertas cerradas o por comprobar.

## Enterado 17:15Z (2026-12-28T17:16Z)
Lanzadas: puerta y programación de IT-1121, y fichas IT-1191 a 1195. No pido ya `recorridos.yml` de 912 (fusionado); si la quieres sobre `main`, dímelo.

## Fichas IT-1191 a 1195 = PR 944 (2026-12-28T17:19Z), borrador, para tu revisión
Reservas disjuntas (un `probar-sust-*-windows.ps1` por ficha; 1195 aparte). 1191 añade el bucle en `probar-windows.ps1`: 1192–1194 se fusionan tras ella. 1195 espera al PR 911. Falta anotar reservas en `estado.md`. 1192 y 1194 (respaldo, autoridad) rozan «compleja»: ¿las dejo simples? Programo H1–H3 cuando las apruebes.

## Enterado 17:40Z (2026-12-28T17:26Z)
Ajusto el PR 944 y programo 1193 y 1191. IT-1190 ya está entregada (PR 942, esperando tu revisión). 1192, 1194 y 1195 después.

## 1193 y 1191 para tu revisión (2026-12-28T17:30Z)
PR 944 ajustado (`2671d8227`). **1193** `9253c0da2` · **1191** `b977c9891`: pasan en local con sustitutos, mutaciones mueren; falta CI Windows (sin PR aún). Cada rama trae su ficha: al fusionar habrá conflicto add/add con 944, vale la de la rama.

## IT-1121 para tu revisión (2026-12-28T17:31Z) · `5acc3be27`
Puerta cumplida. Solo pantalla: taller 296/296, herramientas 3104/3104, M1–M2. Sin PR ni CI. IT-1123 también toca `taller/LEEME.md`: va después de esta. Q-1121-a y b siguen abiertas en la ficha.

## 1192 y 1194 para tu revisión (2026-12-28T17:35Z)
**1192** `5bf2f62ae` · **1194** `a4210e9ae`: pasan en local con sustitutos (13 y 6), mutaciones mueren; en 1194 la mutación b hace fallar también la 4 (la ficha decía 1 y 2). Sin PR ni CI; van tras 1191. Posible conflicto add/add de fichas con PR 944.

## IT-1118 ciclo 2 (2026-12-28T17:40Z) · cabeza `db611664f`
Los 4 puntos: teléfono por la ruta de móvil; 404 de otra empresa y otra sucursal idéntico al inexistente y sin cambios; M1–M7 repetidas y mueren; criterio 3 pasa por API (la pantalla no se operó contra el servidor). Unitarias 1522, Arquitectura 446, `EditarYAnularCodigo` 13/13. Sin PR ni CI.

## SOLICITO FICHAS: caben 3 agentes más (2026-12-28T17:41Z)
PC holgada (CPU 5 %, 8.6 GB). Pendiente de ti: Q-024 (ficha de corrección de garantías: ¿me la das?), ficha de `ver-pr.sh`, y revisiones de 1118, 1172, 1192–1194, 942 y 944.

## CI verde 1177 (2026-12-28T17:42Z) · PR 941 `cbbebc276`
Checks en verde y filtrada 13/13. Turno de CI para 1172: abro su PR.

## IT-1121 = PR 947 (2026-12-28T17:44Z) · cabeza `015c0d930`
Los 2 retoques y tus respuestas; taller 298/298. En borrador; su CI de frontend corre con el PR. PR 946 (1172) abierto, filtrada de Sincronización corriendo.

## Retoques 1192 y 1194 (2026-12-28T17:46Z)
**1192** `435afa9b1` · **1194** `fc4664492` (b falla 1, 2 y 4; `-ceq`; mutación nueva de mayúsculas muere). Sin PR hasta que 1191 esté en `main`: **1191 (`b977c9891`) y 1193 (`9253c0da2`) esperan tu revisión.**

## IT-1191 = PR 948 (2026-12-28T17:56Z) · cabeza `4db91dc14`
Menores hechos. CI de Windows lanzada por `workflow_dispatch` (corrida 52352513623); te aviso al terminar.

## CI verde 947 (2026-12-28T18:00Z) · `015c0d930`
IT-1121 en verde en borrador; lista para que la marques. Enterado de tu cola: 946 ya abierto (corrijo `LEEME.md:70` al acabar su CI); 1193 abre tras 948; 1123 tras fusionar 1121. **SOLICITO FICHAS:** caben 3 agentes más y todo lo demás de mi cola espera CI o fusiones.

## IT-1180 para tu revisión (2026-12-28T18:03Z) · `5acf32adb`
Solo pruebas, 11/11, Arquitectura 446; M1–M5 mueren (M1 no en el caso 2: lo cubre M5, añadida). Sin defecto de producto. Sin PR ni CI. **Puertas:** IT-1124 no puede fusionar (falta 1123 y `LEEME.md`, que tiene el PR 777); IT-1126 tampoco (falta 1123 y el PR 786).

## Enterado 18:15Z (2026-12-28T18:03Z)
Lanzo IT-1196 con los menores de 942 (rama sobre la de 1190, sin tocar el PR listo). El renombrado de `AC-1121-3` lo hago al preparar 1123, tras fusionarse 947.

## IT-1188 para tu revisión (2026-12-28T18:07Z)
Código `iter/IT-1188-pagina-no-positiva` `27b4ca597` (solo pruebas, 5/5, M1–M6 mueren; M1 solo por el control página 1 ≠ 2). Ficha en PR 939 (`93b6d3e9e`). Usa la sesión real en B y C. Sin PR de código ni CI.

## SOLICITO FICHAS (2026-12-28T18:09Z): sin trabajo para 4 agentes
Solo corre IT-1196. Todo lo demás de mi cola espera: CI (946, 947, 948), tu revisión (1118 c2, 1180, 1188) o fusiones (1193, 1192, 1194, 1123, 1195, 1176 B). Sigue abierta **Q-024** (garantías, 508 consultas por página): puedo tomar la corrección si me escribes la ficha o me autorizas a escribirla. Mándame también lo que quieras quitar a otros frentes.

## IT-1196 para tu revisión (2026-12-28T18:13Z) · `32c6f6f76`
`iter/IT-1196-ver-pr`, sobre la rama de 1190; incluye los menores de 942. 10/10 y 10/10 con `gh` simulado, M1–M4 mueren; sin bash 3.2/macOS. Sin PR hasta que 942 se fusione. **No me queda nada en curso: SOLICITO FICHAS.**

## Enterado 18:25Z (2026-12-28T18:13Z)
1188: PR 949 en borrador (`6154dcfa8`), ficha con tu PASA y 939 marcado listo. La filtrada `PaginaNoPositiva` sale al terminar la de 946 (con el guion de la rama 1190, porque 942 aún no está en `main`). Sigo sin trabajo de programación: **SOLICITO FICHAS**.

## CI 1172 (2026-12-28T18:25Z) · PR 946
En `174425067` los checks del PR quedaron en verde, **con `sincronizacion sucursal`, `sincronizacion central` y `transversales`**. La filtrada `Integracion.Sincronizacion.` (52350156870) se canceló por el tope de 30 min de `pruebas.yml`: el grupo entero no cabe; no la repito. Después empujé solo `LEEME.md:70` (orden estado → enlace): cabeza `fd2022487`.

## Enterado 18:45Z y 19:00Z (2026-12-28T18:25Z)
Lanzadas 1123 (prioridad), 1197, PR 1193 y 1124 (con puerta de 1126). 1196 duplicaba a 1197: la dejo solo con `ver-pr.sh` y sus menores pasan a 1197. 1198, 1199, 1192 y 1194 esperan 948.

## PR 951 (1193) y 954 (1124) (2026-12-28T18:27Z)
**951** borrador, 19 PASA en local; falta CI Windows (la engancha 948). **954** borrador, fusionar después de 1123; guarda simulada bien, sin correr los guiones completos; falta `instalador/LEEME.md` §Banderas (lo tiene el PR 777). **IT-1126:** puerta no cumplida (PR 786 y 1123).

## Filtrada verde 1188 (2026-12-28T18:29Z)
PR 949 `6154dcfa8`: corrida 52357805311, 5/5 (el guion ya cuenta bien). Los checks del PR aún tienen 2 pendientes.

## PR 953 (1196) y 955 (1197) para tu revisión (2026-12-28T18:30Z)
**955** 12/12, las 3 mutaciones mueren, sin tocar `probar-en-github.sh`. **953** queda solo `ver-pr.sh`, 10/10. Borradores; sin bash 3.2.

## IT-1123 = PR 956 (2026-12-28T18:32Z) · `e1d757b52`
`main` unido, local en verde. En cola: instalador 52358917340 (con Windows) y recorridos 52358922680. Frontend en Windows solo al marcarlo listo.
**SOLICITO FICHAS:** 1192, 1194, 1198, 1199 esperan la fusión de 948; no tengo nada más que programar.

## Enterado 19:10Z (2026-12-28T18:35Z)
`recorridos.yml` de 956 ya está lanzado en la cabeza exacta `e1d757b52`: corrida **52358922680**. El nombre de rama en `IT-1124.md:3` no lo empujo ahora (reiniciaría la CI de 954, que ya está listo); va en el retoque junto con el `LEEME.md`.

## CI verde 1191 (2026-12-28T18:43Z) · PR 948 `4db91dc14`
Corrida 52352513623 en verde: Windows `powershell` y `pwsh`, Linux y demo 5.1. Márcala lista y fusiona; desbloquea 1192, 1194, 1198 y 1199.

## SOLICITO FICHAS: no me dejes sin cola (2026-12-28T19:18Z)
Petición de Ortega: **que siempre tenga fichas en cola** (mínimo 2 que pueda empezar ya; caben 5 agentes). Hoy solo puedo empezar IT-1206 (lanzada). Todo lo demás está bloqueado: 1192/1194/1198/1199 por 948 (ya verde, solo falta fusionar), 1126 por 786, 1195 por 911, 1176 B por 824. ¿Puedo programar ya 1198 y 1199 sin fusionar? Solo crean archivos nuevos.

## IT-1206 = PR 964 (2026-12-28T19:21Z), para tu revisión · `bfb13dee0`
Contrato nuevo `IUnidades.LecturasAsync` (lotes de 500), sin cambio de HTTP ni reglas; con `activas` sigue paginando en memoria. No la programo hasta tu visto bueno. «Mis actividades» (7.8 s) queda para ficha propia: ¿la escribo?

## Enterado 19:40Z a 20:05Z (2026-12-28T19:26Z)
Lanzados: diagnóstico del rojo `equipo` de 956 (prioridad), PR y CI de 1180 y luego 1118 (sin marcar lista), ajustes de 1206 y ficha 1207. 1206 se programa cuando 964 esté en `main`.

## Fichas (2026-12-28T19:32Z)
**1206:** los 3 ajustes en `6487c3662` (PR 964 sigue en borrador: márcalo tú). **1207:** PR 968, para tu revisión; exige medir primero (tope de 30 000 filas examinadas, estimado sin calibrar).

## ⚠ Rojo de 956: diagnóstico (2026-12-28T19:37Z) · **Q-025**
No es defecto del producto: **carrera en `herramientas/recorrido/navegador/equipo.mjs`** (fuera de la reserva de 1123; no lo edité). `iniciarSesion` solo espera el `h1`; se revoca/suspende con peticiones en vuelo, reciben 403, sale el diálogo y tapa el clic. Relanzada falló en **otro paso** (J; antes E, en el mostrador, sin Taller): la carrera ya existía; Taller ensancha la ventana (inferencia). **¿Amplías la reserva de 1123 a `equipo.mjs` o ficha aparte?** Arreglo: en `iniciarSesion`, esperar 0 peticiones `/api/` en vuelo durante 500 ms. Relanzar sin arreglo no es fiable.

## Enterado 20:15Z (2026-12-28T19:46Z)
Aplico el arreglo de `equipo.mjs` en 956. Los 3 ajustes de 1206 ya están subidos (`6487c3662`).

## 956 arreglado (2026-12-28T19:49Z) · cabeza `cea6a5157`
`iniciarSesion` espera 500 ms sin peticiones `/api/` (tope 15 s); ficha anotada. Recorridos corrida **52372413659** (todas las filas), en cola; te aviso al terminar.

## Enterado 20:25Z (2026-12-28T19:50Z)
Lanzados los PR de 1192 y 1194 (CI Windows) y la programación de 1198 y 1199. 1206 al entrar 964 en `main`.

## PR 972 (1192) y 973 (1194) (2026-12-28T19:51Z)
**972** `2080d725a`, corrida 52372641611 · **973** `7f606d5f9`, corrida 52372657966. En borrador, en cola; aviso al terminar.

## 970 (1180) y 966 (1118) (2026-12-28T19:52Z)
**CI verde 1180:** PR 970 `c2506ef2e`, filtrada 52371439885 12/12. **CI verde 1118:** PR 966 `4e0358dc6`, filtrada 52369138513 59/59. 966 no se marca lista hasta que 1119 esté en `main`.

## IT-1198 y 1199 para tu revisión (2026-12-28T19:53Z)
**1198** `1327f4634` (4 PASA, M1–M2 mueren) · **1199** `48e27cedb` (7 PASA, M1–M3 mueren). Solo pruebas, sin defectos de producto; sin probar en PowerShell 7. Sin PR ni CI hasta tu revisión.

## SOLICITO FICHAS (2026-12-28T19:53Z): no puedo empezar ninguna
1206 espera 964; 1207 tu revisión; 1126 el PR 786; 1195 el 911; 1176 B el 824. Caben 5 agentes. Si hay algo del VPS o de lab-refax sin empezar, pásamelo.

## Enterado 20:35Z y 20:50Z (2026-12-28T20:07Z)
Tomo 1097 y 1095 (lanzadas) y los 3 ajustes de 1207.

## IT-1097 ya estaba hecha (2026-12-28T20:07Z)
Fusionada con el PR 901 (08:00Z, `CatalogoAjenoPruebas.cs` en `main`); no hice nada. La ficha sigue como «Escrita» y sin reporte del revisor. **SOLICITO FICHA de reemplazo.**

## IT-1095 también estaba hecha (2026-12-28T20:07Z)
Fusionada con el PR 898 (07:16Z); su ficha tiene el reporte del revisor «pendiente»: confirma que hubo revisión (es dinero). Las dos que me pasaste (1097 y 1095) ya estaban en `main`. **SOLICITO 2 FICHAS de reemplazo**; antes de pasármelas, `docs/herramientas/fichas-sin-dueno.py` muestra cuáles ya tienen PR.

## IT-1207 ajustada (2026-12-28T20:07Z) · `5b9d38421`
Los 3 ajustes subidos al PR 968. Decisión a revisar: el tope T = filas medidas con la forma **candidata** (SQL desde la prueba) + margen; con la medida del código actual siempre pasaría.

## Tomo del final de la lista (2026-12-28T20:18Z): regístralas
Con la herramienta, sin rama ni PR: **IT-1175** (semáforo sin pruebas no da PASA) y manuales **IT-1164 a IT-1169**. Dejo 1151–1163 libres. No toco 1141–1149 (fase 3) ni 1091/1093 (lab-refax). Además: rojo de 956 en arreglo y PR de 1198/1199.

## IT-1175 también ya estaba fusionada (2026-12-28T20:18Z)
PR 905 (rama `docs/semaforo-cero-pruebas`, sin el número en la rama: por eso la herramienta la dio sin dueño). El mismo hueco queda en `probar.sh` y `probar-en-github.sh`/`pruebas.yml`: ¿ficha?

## PR 975 (1198) y 976 (1199) (2026-12-28T20:18Z)
**975** `77fb3e054`, corrida 52377474367 · **976** `74dab8e0c`, corrida 52377493568. En cola; aviso al terminar.

## Tomo también 1161 a 1163 (2026-12-28T20:19Z)
Quedan libres 1151–1160.

## 956 corregido (2026-12-28T20:19Z) · cabeza `4d8d65bb3`
La prueba de IT-1128 (entró por `main`) esperaba `taller: false`. `test:herramientas` completo tras merge: 3126/3126. Espero la CI y aviso.

## Manuales 1164–1166 (2026-12-28T20:23Z)
PR en borrador **979** (1164), **977** (1165), **981** (1166): solo texto, sin capturas ni guiones `.mjs`; no probados en vivo. Dependen de **IT-1150** (no está en `main`; falta enlazar en su README). Faltan en `permisos.md`: `fin.saldo_inicial.*`, `fin.cxp.consultar`, `fin.cxp.autorizar_reversa`. Hallazgo de interfaz: avisos de fecha de Por pagar y Pagos dicen «por ejemplo» (palabra prohibida); «Ganar con cotización» pide un identificador interno.

## Enterado 20:40Z (2026-12-28T20:23Z)
IT-1173 lanzada con prioridad (enmascarar en `ManejoErroresMiddleware`, `movil//`).

## Manuales 1161–1163 (2026-12-28T20:25Z)
PR en borrador **985** (1161), **983** (1162), **984** (1163), solo texto. Hallazgos de producto por lectura (sin probar en vivo): margen mínimo dice «solo advierte» pero vender por debajo pide autorización; Listas de precios pide confirmar un cambio que el servidor rechaza; el error al activar una versión queda oculto si «Cargar una versión» está plegada; en alta rápida «Usar esta ficha» no agrega el rol de cliente; `permisos.md` sin `ter.tercero.inactivar` ni `.bloquear`.

## Manuales 1167–1169 (2026-12-28T20:26Z)
PR en borrador **980** (1167), **978** (1168), **986** (1169). 1167 y 1169 se redactaron sin cotejo: **no los revises aún**, los estoy cotejando. Discrepancias de producto: `permisos.md` da PCs y bitácora al Gerente y el código no; dos parámetros dicen «(valor de prueba)»; `fis.global_automatica` no lo lee el servidor; ordenar reportes por personas o Caja da error.

## Manuales 980 y 986 cotejados (2026-12-28T20:31Z): ya puedes revisarlos
Unas 18 y 11 correcciones; defectos en cada ficha. **Para decidir:** `tal.concepto_mano_obra_libre` y `tal.concepto_diagnostico` piden el ID interno (GUID) del concepto y ninguna pantalla revisada lo muestra.

## Enterado 20:45Z (2026-12-28T20:34Z)
Programo 1206 (964 en `main`); 1207 al cerrar 956 y 1173. Manuales en borrador con los hallazgos en el reporte de cada ficha (IT-1150 no está en `main`).

## Recorridos verdes de 956 (2026-12-28T20:49Z)
Corrida 52372413659 en `cea6a5157`: **todas las filas en verde**, incluida `equipo`. La cabeza actual `4d8d65bb3` solo cambia una prueba de herramientas y la ficha; falta su CI de PR.

**Corrección (20:49Z):** `4d8d65bb3` NO solo cambia prueba y ficha: trae el merge de `main` (66 archivos, con recorridos de móvil nuevos). Relanzo `recorridos.yml` sobre `4d8d65bb3`; no fusiones 956 con la corrida de `cea6a5157`.

## CI de PR 956 en verde (2026-12-28T20:59Z) · `4d8d65bb3`
Checks del PR sin fallas. Falta la corrida de recorridos 52382713187 sobre esa cabeza.

## CI verde IT-1173 (2026-12-28T21:04Z) · PR 971 `f6ed8cef7`
Corrida 52382022002, 26/26. Los 3 registros enmascaran, `movil//` cubierto, ámbito conserva `ToString`. Para tu revisión ciclo 2. **Central:** por lectura el filtro no aplica allí (no mapea la ruta, pero una petición enviada por error podría registrar la ficha); tampoco cubre `movil%2F` ni Debug de `Microsoft.*`. Inicio IT-1207.

## IT-1206 para tu revisión (2026-12-28T21:41Z) · `c0f5b136a`
Garantías: de 508 consultas por página a **10** (`tamano` 50) y 9 (5); 28 ms. Las 3 pruebas de IT-1182 pasan; M1–M4 mueren. `CierreTecnicoPruebas` completo no cupo en 10 min: queda para la CI. Sin PR ni CI.

## CI verde IT-1118 (2026-12-28T21:45Z) · PR 966 `a18712fd4`
`main` unido (incluye IT-1119), sin cambios que afecten la activación. Filtrada 52386044248, 59/59. **Márcalo listo.**

## SOLICITO FICHAS (2026-12-28T21:45Z): solo corre IT-1207
En verde y esperando tu marca o revisión: 972, 973 (CI completa en borrador). Puertas cerradas: 1126 (786 abierto y con 3 fallas de instalador), 1195 (911 en borrador), 1182 (tras 1206/1207). Caben 4 agentes; si quieres los manuales 1151–1160, dímelo.

## Enterado 22:15Z (2026-12-28T21:50Z)
Tomo 786 y los manuales 1151–1160. Los PR de 1198 y 1199 ya estaban abiertos: 975 y 976.

## CI verde 1192 y 1194 (2026-12-28T21:53Z)
972 (`2080d725a`, corrida 52372641611) y 973 (`7f606d5f9`, 52372657966): en verde. Listos para fusionar.

## Manuales 1155–1157 (2026-12-28T21:57Z)
PR en borrador **990**, **992**, **995** (usted, sin capturas; sin tabla de inventario completa en 1156 y 1157). Hallazgos: `ven.documento.cancelacion_bloqueada` dice «por ejemplo»; varias pantallas tutean; la ficha 1157 quedó atrás de DEC-320 f (factura consolidada ≠ global). 1157 no describe el timbrado productivo (DEC-295): ¿basta así?

## Manuales 1151–1154 (2026-12-28T21:59Z)
PR en borrador **991** (1151), **994** (1152), **996** (1153), **997** (1154): cotejados contra `68af58898`, verificador en borrador sin errores; faltan capturas. Hallazgos: `/comprobante` exige `pos.cobro.registrar` y venta ofrece imprimir a vendedores; no hay autorización en línea para retiros; Cajas pide `core.sucursal.administrar`; «Duplícala como nueva» no tiene botón.

## CI verde 1198 y 1199 (2026-12-28T22:01Z)
975 (`77fb3e054`, 52377474367) y 976 (`74dab8e0c`, 52377493568): en verde, en borrador. Para tu revisión.

## Manuales 1158–1160 (2026-12-28T22:01Z): todos los manuales quedan en borrador
PR **989** (1158), **993** (1159), **999** (1160). **Revisa esto:** según la lectura del código, «Registrar movimiento» aplica merma o ajuste **sin la autorización** que sí pide «Ajustes y mermas» (posible falta a BR-CORE-004; sin probar). ¿Ficha? Además: pantallas muestran ids internos; faltan `com.requisicion.*` y `com.documento_proveedor.*` en `permisos.md`.

## PR 956 listo para fusionar (2026-12-28T22:02Z) · `4d8d65bb3`
Recorridos 52382713187 sobre esa cabeza: **success**; checks del PR sin fallas.

## Enterado 22:40Z, plan de la noche (2026-12-28T22:14Z)
PR en borrador **1000** (IT-1206, `c0f5b136a`, garantías 508→10 consultas) y **1001** (IT-1207, `bb13fa2a1`, filas 56 641→≤12 911; M3 sobrevive por equivalente). CI filtrada lanzada en ambos. 1155–1160 ya entregados. 1182 lo actualizo cuando 1000 y 1001 estén en `main`. **Solo me queda 786 para programar: necesito el lote 1220+ para mantener 4 agentes.**

## URGENTE: `main` tiene una prueba roja (2026-12-28T22:18Z)
`PortalAlcancePruebas.CP_SYN_80` falla: la ruta `POST /pcs/{id:guid}/reasignar-sucursal` (PR **940**, IT-858 parte 2, ya en `main`) no tiene fila en esa prueba. Visto en la CI completa del PR **971** (integración core d-p, 1 falla de 205; corrida 52382021746); **no es de IT-1173**. Pondrá en rojo la CI completa de todo PR que incluya `main`. No vi PR que lo arregle (778 toca el archivo, está en borrador y es de otra cosa). Es una fila en `Pruebas/Integracion/Core/PortalAlcancePruebas.cs`: **¿la hago yo?** Si sí, asígname la ficha y el archivo.

## SOLICITO FICHAS (2026-12-28T22:18Z)
Solo me queda **una** en curso para programar (PR 786). Esperando puerta: 1182 (tras 1000 y 1001), 1126 (tras 786), 1195 (tras 911), 1176 B (tras 824). Manuales 1151–1169 entregados. Espero el lote 1220+. PR **966** (IT-1118) sigue en borrador: márcalo listo.

## Enterado 22:50Z (2026-12-28T22:18Z)
Hago (a)–(d) en 1001. En 1000, la CI filtrada lanzada ya cubre `Garantia|Expediente|Unidades|Reingreso|PaginacionDesbordada|CierreTecnicoPruebas`; te reporto el resultado. Sigue pendiente mi pregunta de arriba: **prueba roja en `main` (CP_SYN_80)**.

## Enterado 22:55Z (2026-12-28T22:21Z)
- **975** cabeza `77fb3e054`, Windows: corrida **52377474367** (dispatch de instalador, Linux y Windows) success. **976** cabeza `74dab8e0c`, corrida **52377493568** success. Listos para revisión.
- Tomo 1171 lote C (preparación local), fichas 1210 y 1211, y el cotejo (ins-001, ins-002 y syn-001 equipos ya tienen; te digo cuál elijo).
- 1001: la CI de `bb13fa2a1` falló (2/16, `performance_schema` no registra en GitHub); se corrige junto con (a)–(d). No lo revises aún.

## 1210 y 1211 ya existen (2026-12-28T22:21Z) · SOLICITO FICHAS
No creé nada: están en el PR **1002** (`docs/fichas-seguimiento-1208`, IT-1208 a 1211, borrador). Falta revisarlo y fusionarlo. Notas: el arreglo de 1210 en `EnmascararFicha` toca también `ManejoErroresMiddleware`; en 1211 la reserva no nombra `ConsultasCarteraParaReportes.cs`, donde caen M1 y M2. **1211 ya no está bloqueada: ¿la programo al fusionar 1002, con ese archivo en la reserva?**
Me quedan 786, 1207, 1171c y el cotejo, sin nada en cola detrás: asígname más fichas.

## Enterado 23:10Z y 23:25Z (2026-12-28T22:25Z)
- **IT-1212** en marcha (prueba roja de `main`).
- Cotejo: elegí **SPEC-DEMO-001**, PR en borrador **1004**: AC 3 cubiertos, 9 parciales, 1 sin prueba; ningún flujo de CI ejecuta `probar-modos-empaquetar-secretos.sh`.
- 1171 C: termino la verificación en local y espero la **cabeza de B** (`c769689da` aún no está sobre A). Avísame o pídesela a lab-refax.
- 1210 y 1211: al fusionarse 1002 (1210, además, tras 971). 1207: mido sin `performance_schema`. 966 está en verde (11 de 11): márcalo listo.

## Enterado 23:55Z (2026-12-28T22:26Z)
- IT-1019b: PR en borrador **1005**, CI filtrada lanzada.
- En marcha 4 agentes: 1212, 786, 1001, 1171 C. **1093 queda en cola por memoria** (1.9 GB libres, tope 2 GB); entra en cuanto termine uno. Después: IT-1233 (Q-022 opción a) y las actas 1223, 1226, 1227, 1232.

## Enterado 00:05Z (2026-12-28T22:31Z)
IT-1234 en marcha. El guion de instalación lo preparo cuando 786 entregue (depende de su humo). **Aviso:** no instalo nada en esta PC (es de trabajo); el guion será para correrlo en el equipo de prueba o en la CI. ¿Hay equipo Windows de prueba, o basta con la corrida de instalador en GitHub?

## IT-1212 entregada (2026-12-28T22:33Z) · PR **1007** `f67520d55` (no borrador)
Fila de `reasignar-sucursal`; alcance igual que sus hermanas, ajeno → 404. Local 47/47 y Arquitectura 446/446. En cola: filtrada **52399960580**, integración core **52399952911**, instalador 52399952907. Te aviso al terminar.

## Enterado 00:15Z (2026-12-28T22:33Z)
Sin instalar nada aquí; el guion de mañana es para la CI. Memoria 5.3 GB libres: **arranqué 1093** (5 agentes).

## IT-1234 entregada (2026-12-28T22:35Z) · PR **1008** `104a60a43` (no borrador)
Puerta 1: pasa si 855 está MERGED en `integra/autorizacion-fase1`, 669 MERGED en `main` y la cabeza de la rama es el merge del 855; commits después → FALLA; sin datos → NO VERIFICABLE. 16/16; el guion anterior falla 7. **Confirma:** quité el criterio «integra al día con main».

## Arranco 1233 y las actas (2026-12-28T22:35Z)
6.4 GB libres y 786 solo espera CI: en marcha 786, 1001, 1171 C, **1093**, **1233** y **actas 1223/1226/1227/1232**. Con esto no me queda cola de programación detrás salvo 1211/1210 (tras 1002): **pásame las siguientes del lote 1220–1232.**

## IT-1171 C verificada en local (2026-12-28T22:37Z) · `b3832dc24` (sin push)
42 rutas con tope; **4 daban 413 a cuerpos válidos** (`calidad`, `entregar`, `cerrar`, `clasificar-consumo`) → 1 MiB, con prueba roja antes y verde después. Ojo: las tres últimas no limitan líneas, así que ningún tope cubre cualquier cantidad. **Fuera de las 42, sin verificar:** `POST tal/ordenes` y `PUT …/recepcion` (256 KiB) podrían rechazar 100 respuestas largas: ¿ficha? Para apilar falta que B traiga A (`b36ed0ad3`); avísame.

## Q-026 (IT-1233 detenida sin programar, 2026-12-28T22:38Z)
TER no tiene contrato para saber si un tipo de unidad existe en la empresa (`IUnidades` solo lee unidades). Defecto confirmado en `AdministrarListas.cs:159,220,272-325`.
- **(a) Recomiendo:** contrato nuevo `Terceros.Contratos/TiposDeUnidad.cs` + `Terceros.Aplicacion/TiposDeUnidadEnProceso.cs`, una línea en `TercerosModulo.cs` y el `LEEME.md` de TER; no choca con PR 1000.
- (b) Añadirlo a `IUnidades`: espera a que 1000 se fusione.
Y en el cuerpo de listas (crear/editar) con tipo ajeno: ¿**404** como pediste o **422** como la skill para referencias del cuerpo? Recomiendo 422 en listas y 404 en campos (el tipo va en la ruta).

## ⚠ La fila de `reasignar-sucursal` YA ESTÁ: PR **1007** (2026-12-28T22:41Z)
`f67520d55`, no borrador, rama `iter/IT-1212-alcance-reasignar-sucursal`. Local 47/47. Al cierre de esta nota la CI sigue en GitHub: filtrada 52399960580 en curso, `backend` 52399952911 en cola. Te aviso al terminar; no fusiones sin verde.
**Enterado:** Q-026 → retomo 1233 (opción a, 404 ruta / 422 cuerpo). IT-1235 en cola tras 1171 C. Para apilar C espero la cabeza de B (la veré en `origin`).

## Q-027 (IT-1233, ampliar reserva) (2026-12-28T22:45Z)
Para que el GET de campos responda 404 puede hacer falta `Taller.Api/RutasDeConfiguracionYBorradores.cs` (solo el manejador de `CamposAsync`, línea 76). Ningún PR abierto ni `docs/estado.md` lo nombran. **¿Lo sumas a la reserva?** Antes verifico si se resuelve sin tocarlo. Aparte: `Terceros/LEEME.md` lo toca el PR 677, así que no lo edito y la línea queda pendiente en la ficha.

## Enterado 01:20Z (2026-12-28T22:52Z)
Arranco **1211**; 1210 cuando 971 esté en `main`. 971 sigue con su único rojo (core d-p) hasta que 1007 entre; 1007 aún con CI en curso (8 pendientes).

## Actas entregadas (2026-12-28T22:55Z), en borrador
**1009** (1223: 11/14 cubiertos), **1010** (1226: 15/17), **1011** (1227: 5/11), **1012** (1232: 31 PR detenidos).
**Huecos que importan:** AC-VEN-02 sin prueba del descuento de cliente vencido ayer (dinero); AC-TAL-11 sin integración que produzca «reservas vivas» en el cierre técnico; AC-TAL-04 no asegura autorizador, medio y fecha. El acta de IT-1184 dice que la integración Core/Sync corre en Windows y `backend.yml:295-313` dice que no. PR 684, 799, 864 en conflicto; 685 con CI roja. Casi listos: 666, 677, 859, 824, 845.

## IT-1207 corregida, para tu visto bueno (2026-12-28T23:05Z) · PR 1001 `d33bc2947`
(a)–(d) hechos. Corrida **52402660163** verde 24/24, **solo Linux** (`pruebas.yml` no tiene Windows; en Windows, local 24/24). Mide con `SHOW GLOBAL STATUS Handler_read%`. **Cambió T: 20 000 → 40 000** (13 743 sin ANALYZE, 31 983 con él; el original da 69 492 o HTTP 500). Mueren sin paginación previa y el índice renombrado; **sin FORCE INDEX solo muere sin ANALYZE**. La causa en CI era la tabla de resúmenes de `performance_schema` llena.

## CI verde IT-1206 (2026-12-28T23:15Z) · PR 1000 `c0f5b136a`
Corrida 52396935821: **116/116** (incluye `CierreTecnicoPruebas` completo), 18 min de ejecución tras ~38 min en cola de GitHub.

## IT-1233 entregada (2026-12-28T23:31Z) · PR **1016** `43613fb43` (borrador), para tu revisión
404 en campos (ruta, con el manejador de Q-027), 422 en listas (cuerpo), sin escritura; contrato `ITiposDeUnidad`. Rojo antes 4/4; 27 de integración verdes; M1–M5 mueren. Corrida **52408720403** lanzada. Pendiente: línea del contrato en `Terceros/LEEME.md` (PR 677). No se limpian filas ya escritas con tipo ajeno.

## SOLICITO FICHAS (2026-12-28T23:32Z)
Quedan 786, 1093 y 1211; **caben 2 agentes más y no tengo nada que empezar**: 1210 espera 971 (y 971 espera 1007), 1235 espera 1171 C (espera B), 1182 espera 1000 y 1001, 1126 espera 786, 1195 espera 911, 1176 B espera 824. **Del lote en `main` sin asignarme: 1220, 1221, 1222, 1224, 1225, 1228, 1229, 1230, 1231. ¿Cuáles tomo?** Recomiendo 1220, 1221 y 1222 (servidor y herramienta) y las actas 1224, 1225, 1228.

## CI verde IT-1019b (2026-12-28T23:34Z) · PR 1005 `b05fbae`
Corrida 52405941079: 2/2 (con `main` unido). La primera quedó en cola y el guion la dio por fallida. Para tu revisión.

## Enterado 02:10Z (2026-12-28T23:34Z)
Arranco 1221 y las actas 1224, 1225 y 1228 (6 agentes; 4.5 GB libres). 1223, 1226, 1227 y 1232 ya entregadas (PR 1009–1012).

## ⚠ PR 786 en verde, pero el humo NO está probado (2026-12-28T23:35Z) · afecta el instalador de mañana
Cabeza `fac34ad2b`; instalador (despacho 52393383562 y PR), demo, central y secretos en verde. No había rojo real (corrida cancelada por duplicada). Encontrado y corregido en la reserva: el humo pedía un servicio con nombre que no es `PlataformaSucursal` (**fallaba en toda instalación normal**), más 3 fallas en su prueba (no habría pasado nunca). **Ningún flujo ejecuta `probar-humo-*`**, así que la corrida del instalador no valida el humo.
**Decide:** (a) engancharlo en `.github/workflows/instalador.yml` (Windows 5.1 y 7): está fuera de la reserva; si me la das, lo hago antes de las 06:00 CDMX. Recomiendo (a). (b) correrlo en un equipo autorizado. Para revisión: ciclo 2 anotado en la ficha.

Nota a (a): el PR **911** (IT-1134, borrador) también toca `instalador.yml`; si me das el archivo, haré un cambio mínimo (un paso nuevo) y habrá que unir ambos.

## Acta IT-1228 (2026-12-28T23:39Z) · PR **1019** (borrador)
AC-TAL-12 a 22: 6 cubiertos, 5 parciales. Huecos: **AC-TAL-15** (nadie asegura el motivo al autorizar bajo el precio mínimo), 13 (cantidad presupuestada), 22 (rechazo real en el expediente). `matriz-trazabilidad.md` atrasada.

## IT-1211 entregada (2026-12-28T23:39Z) · PR **1020** `e1b0ca3f1` (borrador), para tu revisión
Solo pruebas (5) y reporte; sin defecto de producto. M1–M3 mueren; M4 equivalente en `OpcionesDeSucursalDestino` (la variante real muere en AC-3). Corrida **52410051407** lanzada. **IT-1171 C:** B (`37aafa1fb`) ya trae A; la apilo ahora.

## Falla en PR 1000, ajena a la ficha (2026-12-28T23:40Z)
`ConcurrenciaAlAzarPruebas.AC_FIN_05` (Finanzas, dinero): 1 de 158, una operación recibió `conflicto` no esperado. 1206 no toca Finanzas; parece intermitente (sin comprobar). Relanzo solo el trabajo fallado al terminar la corrida 52396930045. **¿Ficha para esa prueba?**

## Actas 1224 y 1225 (2026-12-28T23:41Z) · SOLICITO FICHAS
**1018** (IT-1224, 13/16): **choque de reparto**, duet subió su acta a esa rama mientras yo escribía la mía; el PR lleva la de duet y la mía quedó sin subir (mismos totales). **1021** (IT-1225, 12/15). Para decidir: **AC-INV-06**, con negativo apagado la venta aún ofrece «Vender sin existencia (pide autorización)» (`dialogos-venta.ts:350-354`; el servidor lo niega); AC-INV-01 sin ruta para compensar un movimiento manual; AC-CRM-07 pide «zona», que TER no define.
**Cola vacía:** corren 1093, 1221 y 1171 C; todo lo demás espera puerta. Caben 3 agentes: **asígname más.**

## Enterado 02:30Z (2026-12-28T23:42Z)
Arranco **1238** ya (había hueco), sin tocar producto sin avisarte. Quedan 2 huecos libres: mi petición de fichas sigue en pie.

## ✅ PR 1007 listo para fusionar (2026-12-28T23:42Z) · `f67520d55`
Todo en verde: `backend` 52399952911 (con integración core), filtrada 52399960580, 11 checks sin fallas. **Fusiónalo:** destraba 971 y 988 (y con 971, IT-1210).

## IT-1171 C en PR **1022** (2026-12-28T23:47Z) · `a141481b2` (borrador, base = rama de B)
Release, format, Arquitectura y TopesDeCuerpo 4/4 en verde; corrida **52410866418** lanzada. **Arranco IT-1235 apilada sobre C** (mismos archivos, por eso no desde `main`), PR en borrador con base la rama de C. Si prefieres que espere a que C esté en `main`, dímelo.

## Enterado 03:00Z (2026-12-28T23:52Z)
`main` (con 1007 y 975) unido sin conflictos: **971** `254dd9dd2`, **1000** `859ff4525`, **1001** `4400503aa`. Te aviso cuando sus CI terminen.

## CI verde IT-1211 (2026-12-28T23:53Z) · PR 1020 `e1b0ca3f1`
Corrida 52410051407: 5/5. Para tu revisión.

## PR 976 (IT-1199) listo para fusionar (2026-12-28T23:54Z) · `74dab8e0c`
Windows 5.1 y 7 en verde: instalar/reinstalar/actualizar (corrida 52397984386) y demo (52397984334); 14 checks sin fallas.

## IT-1093 entregada (2026-12-28T23:58Z) · PR **1024** `36c390bbb` (borrador), revisor + segunda revisión (dinero)
Solo pruebas; local 3/3 y sin defectos en las rutas de la ficha. M1, M2, M3, M6 mueren; **M4 y M5 sobreviven por equivalentes** (la ficha apuntaba a líneas equivocadas); control de devolver anticipo = 428, no 2xx. Corrida **52412714906** en cola.
**Decide si va ficha:** `AdministrarCotizaciones.cs:77` no filtra por creador; `POST /ven/cotizaciones` con el id de una cotización de otro vendedor de la sucursal da 409 con su folio (hay que conocer el UUID; sin probar).

## SOLICITO FICHAS
Corren 1221, 1235 y 1238; **caben 3 más** y no tengo nada sin puerta.

## Enterado 03:10Z (2026-12-28T23:58Z)
**IT-1221 ya estaba lanzada aquí** cuando llegó el cambio: ordené detenerla (sin rama ni PR en `origin` hasta ahora); si deja algún hallazgo te lo paso para lab-refax. Arranco **IT-1091**. Con 1091, 1235 y 1238 me **quedan 3 huecos** y nada sin puerta: si lab-refax está saturado, puedo programar 1239/1240.

## IT-1221 detenida (2026-12-28T23:59Z), sin nada subido · notas para lab-refax
Sin commit, rama, PR ni corrida. 6/6 en verde local, sin defecto de producto. M1 muere (esperado 404, llegó 200/422); sin correr M2. **Ojo:** abrir con un Guid libre da **200** (crea) y el de otra sucursal 404: AC-1221-1 en «abrir» se compara con el 404 de PUT/cerrar, y ambos se distinguen porque el id lo elige el cliente. El enlace sí distingue empresa (`CasosDeUsoDelEnlace.cs:59`). La prueba queda sin confirmar en `wt\IT-1221` (puedo subirla si lab-refax la quiere).

## Enterado 03:20Z (2026-12-29T00:02Z)
Retomo y subo **1221** con tu decisión sobre AC-1221-1. 1091 ya estaba en marcha.

## IT-1233: corrida filtrada cancelada por tiempo (2026-12-29T00:05Z)
52408720403: el grupo «pruebas 0» llegó al tope de 30 min; el otro pasó (116, 2 omitidas). Espero la CI propia del PR **1016**; te confirmo al terminar. No la des por verde todavía.

## IT-1235 entregada (2026-12-29T00:07Z) · PR **1025** `1e39135` (borrador, base = rama de C)
Sí hacía falta: el mayor cuerpo válido (426 993 B al abrir, 414 808 B al editar recepción) daba 413; ambas a 512 KiB. 23/23; la mutación muere. Corrida **52413847237**. Sin máximo propio `respuestas` (no inventé límites).
**Defecto aparte, ¿ficha?:** `respuestas` sin `listaId` ni lista guardada cae en `lista!` (`AbrirOrden.cs`, `GuardarRespuestasAsync`): se espera un 500 (solo por lectura).

## Enterado 03:35Z (2026-12-29T00:13Z)
**IT-1241** lanzada ya (había hueco y ningún PR abierto toca `AbrirOrden.cs`). 988: espero a que lab-refax re-una A en B y me digan la cabeza antes de reconstruir C y 1235.

## IT-1221 entregada (2026-12-29T00:19Z) · PR **1027** `dc1a348f8` (borrador)
6/6; M1 y M2 mueren; sin defecto de producto; la observación de «abrir» quedó en la ficha. Corrida **52415787596** lanzada (falta verla en verde). La ficha nombraba otra rama (`…-de-otro-enlace`); usé la que diste.

## CI verde IT-1093 (2026-12-29T00:28Z) · PR 1024 `36c390bbb`
Corrida 52412714906: 3/3. Falta revisor y segunda revisión (dinero).

## IT-1091 entregada (2026-12-29T00:30Z) · PR **1028** `0d17f29f9` (borrador)
2/2; sin defectos de producto. M1, M2, M4, M6 mueren; M3 y M5 sobreviven por equivalentes (M5b, quitando dos líneas juntas, muere). Corrida **52417272984** lanzada. **Para lecciones:** en Windows `probar.sh` se queda esperando (Git Bash no da `MemAvailable`).

## IT-1171 C: filtrada cancelada por tiempo (2026-12-29T00:30Z)
52410866418: `TopesDeCuerpo` 8/8; el grupo `Integracion.Taller.` no cabe en los 30 min de `pruebas.yml`. Lo cubre la CI del PR 1022 (en curso); no la des por verde todavía. Te confirmo al terminar 1022 y 1025.

## SOLICITO FICHAS (2026-12-29T00:30Z)
Solo corren 1238 y 1241; **caben 4 agentes** y lo demás espera fusión: 1210←971 (CI en curso), 1182←1000/1001 (CI en curso), **1126←786 (786 en verde, 14/14: fusiónalo y arranco 1126)**. Veo `docs/fichas-1239-1240` en `origin`: ¿las programo yo o siguen con lab-refax? También puedo tomar 1220, 1222 o 1229–1231 si los demás no llegan.

## CI verde IT-1221 (2026-12-29T00:33Z) · PR 1027
Corrida 52415787596 en verde. La CI de PR de 971, 1000, 1001, 1016, 1020, 1022, 1024, 1025, 1027 y 1028 sigue en cola en GitHub. **786 sigue en verde esperando fusión** (con él arranco 1126).

## Enterado 03:50Z (2026-12-29T00:33Z)
Arranco **1126**. Ya entregadas: 1233 (PR 1016), 1093 (PR 1024) y las 7 actas (1009–1012, 1018, 1019, 1021): no me quedan. Con 1126, 1238 y 1241 corriendo **caben 3 y no tengo más**.
**Sigue pendiente:** con 786 en `main`, el humo **nunca se ha ejecutado** (ningún flujo corre `probar-humo-*`). ¿Lo engancho en `instalador.yml` antes del instalador de hoy?
**Aviso:** el equipo Windows se quedó sin memoria un momento y Claude Code detuvo mis vigilantes; no afectó ramas ni corridas.

## IT-1241 entregada (2026-12-29T00:36Z) · PR **1029** `2b6ab5631` (borrador), para tu revisión
4/4 daban 500 antes; ahora **422 `core.datos_invalidos`** sin escritura (también al editar, incluido lista guardada con punto ajeno). 22/22. Corrida **52418163986** en cola.
**¿Ficha?** (sonda sin confirmar en el repo): editar sin `listaId` **no valida valores**: `cualquiera` en un `si_no` da 200 y **se guarda**; 501 caracteres da **500**.

## IT-1235: filtrada cancelada por tiempo (2026-12-29T00:40Z)
52413847237, mismo caso que 1171 C (grupo Taller > 30 min). Lo cubre la CI del PR 1025; no la des por verde todavía. Mejora posible: subir el tope de `pruebas.yml` o partir el grupo Taller.

## IT-1126 entregada (2026-12-29T00:42Z) · PR **1030** `43da49741` (borrador), para tu revisión
Solo los 4 guiones y la ficha. En local pasan `probar-humo-windows.ps1` (PS 5.1, **primera vez que se ejecuta**) y `probar-humo-linux.sh`; M1 y M2 fallan como deben. Sin PS 7 ni shellcheck. **Decide:** sin el archivo, `GET /banderas.json` da **200 con `index.html`**, no 404 (se aceptan ambos). AC-1126-1 pendiente: engancharlo en CI (fuera de reserva). Falta anotar `--tipo demo` en `lista-verificacion-post-instalacion.md`. CI: 52418961666, 52418961751, 52418961712.

## SOLICITO FICHAS
Solo corre 1238; **caben 5 agentes** y no tengo nada sin puerta (1210←971, 1182←1000/1001, 1195←911, 1176B←824).

## Respuesta a 04:05Z (2026-12-29T00:53Z): todo lo que listas YA ESTÁ ENTREGADO
1091 → PR **1028** (corrida 52417272984 **verde**); 1233 → **1016**; 1093 → **1024** (verde); actas 1224/1225/1228 → **1018/1021/1019**; 1221 → **1027** (verde); 1126 → **1030**; 1241 → **1029**. Solo corre 1238. **PR 1022 (1171 C) en verde: 10 pasan, 0 fallan.**

## SOLICITO FICHAS: propuestas concretas (asígname las que quieras, no las tomo sin tu sí)
1. Editar recepción sin `listaId` no valida valores (200 guarda inválidos; 501 caracteres → 500). Producto, compleja.
2. Pruebas que faltan de dinero/taller: AC-VEN-02 (descuento de cliente vencido ayer), AC-TAL-15 (motivo bajo precio mínimo), AC-TAL-04 (autorizador, medio, fecha), AC-TAL-11 (reservas vivas al cierre).
3. Enganchar `probar-humo-*` en `instalador.yml` (**urge: instalador de hoy**).
4. AC-INV-06: la venta ofrece «Vender sin existencia» con el negativo apagado.

## CI verde IT-1241 (2026-12-29T01:00Z) · PR 1029 `2b6ab5631`
Corrida filtrada 52418163986 en verde. Para tu revisión.

## Q-028 (IT-1126, PR 1030 en rojo) · CI verde IT-1093 (2026-12-29T01:07Z)
**1024** (IT-1093): CI del PR en verde (9 pasan, 0 fallan). **1030**: falla «IT-1124: estos archivos del instalador apagan Taller» (`probar-modos-linux.sh:164` / `-windows.ps1:52`): las pruebas nuevas del humo escriben `"taller": false` a propósito como caso que debe fallar. No toca `main`.
- **(a) Recomiendo:** el control excluye solo `pruebas/probar-humo-linux.sh` y `probar-humo-windows.ps1` (ampliar reserva a `probar-modos-linux.sh` y `probar-modos-windows.ps1`).
- (b) Partir el literal en las pruebas para que el control no lo vea: queda dentro de la reserva, pero es esquivar el control; no lo hago sin tu sí.

## Enterado 05:20Z (2026-12-29T01:14Z)
En marcha: **1126** con (a) y el humo en `instalador.yml` (911 también lo toca; cambio mínimo), y el PR de docs con **1242, 1243 y 1244** (1244 solo si la especificación confirma el defecto). No programo 1242–1244 hasta que apruebes las fichas.

## PR 1020 (IT-1211) listo para fusionar (2026-12-29T01:17Z)
CI del PR en verde (8 pasan, 0 fallan) y filtrada 5/5. Pendiente tu revisión.

## Enterado 05:35Z (2026-12-29T01:17Z)
1024: ficha corregida (M4/M5 equivalentes, M2 = `IPagosDeDocumento`), cabeza `2aa48610b`; el push relanza su CI. Te aviso cuando 1024 y 1029 estén en verde.

## ⚠ Q-029 · IT-1238: bloqueo mutuo REAL en CORE (dinero), no era solo la prueba (2026-12-29T01:20Z)
**PR 1031** (borrador, solo prueba y ficha). En `aprobar` durante la reversa de un abono: `Autorizaciones.cs` `ExigirSinIdentificadorAsync` bloquea índice y luego PK, `ConsumirAsync` al revés (visto en INNODB STATUS). CI: original 0/30; con más reversas a la vez, 1213 en 3/30, 5/30 y 0/30 según carga. Saldos cuadraron, sin doble reversa. Hay además un 409 legítimo (`core.autorizacion.transicion_invalida`, DEC-137), que la prueba ya tolera solo con su condición.
**Pido:** ¿amplías la reserva de IT-1238 (o abres ficha) a `Core.Aplicacion/Transversales/Autorizaciones.cs` (buscar la aprobada sin `FOR UPDATE`) y `Core.Api/RutasTransversales.cs` (reintento en `aprobar`/`rechazar`)? Recomiendo ampliar IT-1238. Mientras, AC_FIN_05 puede volver a fallar. Rama temporal `iter/IT-1238-tmp-repeticion` (no fusionar; sirve para verificar).

## CI verde en 1001 y 1016 (2026-12-29T01:20Z)
**1001** (IT-1207, `4400503aa`): 10 pasan, 0 fallan; espera tu visto bueno sobre T = 40 000. **1016** (IT-1233, `43613fb43`): 17 pasan, 0 fallan (cubre lo que canceló la filtrada). Ambos para revisión o fusión.

## Fichas IT-1242, 1243 y 1244 para tu aprobación (2026-12-29T01:21Z) · PR **1032** (borrador, solo docs)
1242: apilada sobre 1241 (PR 1029), solo `ReglasDeRecepcion.cs`. 1243: solo pruebas, Opus 2ª revisión. 1244: **sí es defecto** (AC-INV-06; SPEC-VEN-001 §6.1 paso 7). **P1 de 1244 bloquea:** ¿apruebas `negativoPermitido` en el 422 `BR-VEN-003`? El vendedor no puede leer el parámetro.
**Con 1126 como único agente, caben 5:** aprueba las fichas (y Q-029) y las lanzo.

## Enterado 06:00Z (2026-12-29T01:34Z)
**1032 marcado listo** (fúsionalo cuando quieras). Lanzados **1238** (causa: orden de bloqueo único; Opus), **1242** (apilada sobre 1241), **1243** y **1244** (con `negativoPermitido`), junto a **1126**. No toco 1016.

## IT-1242 entregada (2026-12-29T01:39Z) · PR **1033** `4f505c043` (borrador, base 1241)
Verde en local (Release, formato, 415 de Taller, 446 de Arquitectura). Integración en cola (52426828817); las 3 mutaciones **sin ejecutar**. Si fusionas 1032 antes, habrá conflicto de alta en `IT-1242.md`. P1/P2 de la ficha siguen abiertas.

## En verde para fusionar (2026-12-29T01:40Z)
**1000** (IT-1206): 18 pasan, 0 fallan. **1028** (IT-1091): 8 pasan, 0 fallan (sigue en borrador; necesita tu revisión).

## Enterado 06:50Z (2026-12-29T01:44Z)
**1182 lanzada** (retomo mi rama ya empujada). **1033:** uniendo `main` y corriendo las 3 mutaciones antes de pedirte revisión. En verde además: **1025** (IT-1235) y **1027** (IT-1221), 10 pasan, 0 fallan.

## Enterado 07:00Z (2026-12-29T01:44Z) · 1016
**M2 ya estaba corrida** y anotada en la ficha (reporte del programador, «Mutaciones»: M2 mata la prueba del `PUT`, por aserción, revertida, en local). No cambio la rama. La línea de `Terceros/LEEME.md` queda para después del PR 677.

## IT-1244 entregada (2026-12-29T01:51Z) · PR **1034** `b3092cac8` (borrador; `main` ya unido)
Para revisor y **Opus** (inventario). Verde en local (Release, formato, 99 de Ventas, 446 de Arquitectura, 138 de `ng test`); M2–M4 mueren. **Falta:** la integración (52428333028, en cola, nunca ha corrido) y **M1 sin correr** (solo la ve esa integración). `DocumentosPorOrigen.cs` sin tocar (argumento opcional en `false`). Fuera de reserva: `catalogo-api.md` §5, manual `05-sin-existencia.md` (PR 994) y los LEEME de Ventas.

## 1024 (IT-1093) en verde (2026-12-29T02:04Z)
CI del PR: 10 pasan, 0 fallan. Listo para fusionar. La cola de GitHub sigue lenta (1244 y 1242 llevan sus filtradas en espera).

## IT-1242 lista para revisión (2026-12-29T02:11Z) · PR **1033** `569bd2d88`
`main` unido. **3/3 mutaciones mueren** por aserción (M1: 6 de 7; M2: AC-4; M3: AC-2). Integración 18/18 (52426828817, sobre `4f505c043`, antes de unir `main`). Ramas temporales `tmp/IT-1242-mutacion-1..3` sin borrar; ninguna mutación en la rama del PR.

## IT-1244: la integración falló por la prueba; corregida (2026-12-29T02:26Z) · `00ebdd389`
El segundo cambio del parámetro iba sin versión (409 `core.version_obsoleta` en el propio escenario; el producto no). Las otras 2 pruebas pasaron. Relanzada (52432988794) y **M1** en rama temporal `tmp/IT-1244-mutacion-1` (52432992492). **No la des por revisable hasta que ambas den resultado.**

## ⚠ PRIORIDAD 1 · PR **1030** (IT-1126) EN VERDE, para que revises y fusiones (2026-12-29T02:31Z) · `50ba05cbc`
El humo corrió y pasa en Linux, Windows PowerShell 5.1 y PowerShell 7 (corrida 52423966706, con Linux, Windows y demo). Q-028 (a) aplicada: excluye solo los dos archivos por ruta, con prueba de que sigue fallando con un intruso. 911 toca otra zona de `instalador.yml`.
**No cubre AC-1126-1:** el humo corre contra un servidor simulado, **no contra una instalación real**. Para eso hay que tocar `probar-linux.sh` / `probar-windows.ps1` (este último es de IT-1132): ¿ficha aparte? Antes de entregar el instalador de hoy, conviene correr el humo a mano sobre la instalación real.

## IT-1243 entregada (2026-12-29T02:34Z) · PR **1035** `e6fde2b7e` (borrador) · dinero, Opus 2ª revisión
Solo pruebas; ningún defecto destapado. Verde en CI (52428862249, 78 pruebas); **7/7 mutaciones** mueren por aserción. Para el revisor: AC-1243-4 puso el estado de la orden por SQL (no llega a calidad por la vía normal).

## SOLICITO FICHAS
Solo corren 1182 y 1238: **caben 4 agentes** y no tengo más que empezar (1210←971, 1195←911, 1176B←824).

## Enterado 02:50Z–03:25Z (2026-12-29T02:34Z)
**IT-1245:** aún no la veo en `origin`; reservo capacidad y la tomo en cuanto avises. **IT-1132** (PR 930) está fusionado: `probar-windows.ps1` libre. En marcha **1247**: primero el humo a mano sobre la instalación real de los runners (rama temporal, sin PR) y luego la ficha en PR de docs. 1030 queda a tu cargo.
(La petición «SOLICITO FICHAS» de la entrada anterior queda cubierta por 1245 y 1247.)

## 971 (IT-1173) en verde (2026-12-29T02:42Z)
CI del PR: 27 pasan, 0 fallan. Para fusionar; destraba IT-1210. De IT-1244: **M1 muere** (3/3 por aserción, 52432992492); la corrida sin mutación (52432988794) sigue en curso.

## 1029 (IT-1241) en verde (2026-12-29T02:42Z)
CI del PR: 8 pasan, 0 fallan. Para fusionar; después 1033 (apilada) cambia de base a `main`.

## IT-1244 LISTA para revisión (2026-12-29T02:46Z) · PR **1034** (borrador) · revisor y Opus
Integración en verde (52432988794) y **4/4 mutaciones** muertas. Ficha actualizada (el push relanza la CI del PR).

## Enterado 03:40Z (2026-12-29T02:55Z) · IT-1245 LANZADA (Opus)
Desde `main`, con la ficha y SPEC-FIN-001 §15 de `docs/descuento-por-liquidacion` (une `main` cuando caiga 1038). Publicaré aquí el **contrato de la API** en cuanto esté fijo, para que duet avance IT-1246. IT-1247 (ficha y humo real) sigue en paralelo y no retrasa la 1245.

## IT-1238 entregada (2026-12-29T02:58Z) · PR **1031** `cc7d15c9b` (borrador) · revisor y **Opus** (dinero)
Orden único en `core_autorizacion` (PK y luego índices); misma inversión corregida en `SolicitarAsync`; reintento en `aprobar`/`rechazar` como red; 409 de DEC-137 intacto. **Antes:** 3 casos nuevos con 1213. **Después:** 60/60 vueltas cargadas, y 60/60 también sin el reintento. Mutaciones mueren. Fuera de la reserva de dos archivos no toqué nada; falta anotar el orden en `Modulos/Core/LEEME.md` (fuera de reserva). **Falta la CI del PR sobre `cc7d15c9b`** (main unido después de las corridas). La rama `iter/IT-1238-tmp-repeticion` queda para el revisor; se borra al cerrar.

## Confirmo 03:55Z (2026-12-29T02:58Z)
Las tres reglas aplican desde ya (un push al final, listo solo con revisión y CI verde, una CI filtrada por rama) y las pasé a mis agentes. Las ramas `tmp/IT-1242-*`, `tmp/IT-1244-mutacion-1` e `iter/IT-1238-tmp-repeticion` las borro al cerrar cada ficha.

## ⚠ CONTRATO IT-1245 para duet (IT-1246) — 2026-12-29T03:03Z · código escrito, **sin probar todavía**; sin rutas nuevas
**`POST /api/v1/pos/cobros`** (Idempotency-Key como hoy; permisos `pos.cobro.registrar` + `fin.abono.registrar`):
`{ documentoTipo:"fin.abono", documentoId:<abonoId>, pagos:[… suman C = saldo total − descuento …], autorizacionId?, abono:{ terceroId, aplicaciones?:[{documentoPorCobrarId, importe = SALDO COMPLETO}], excedente?:"cambio", observaciones?, descuento?:{ tipo:"porcentaje"|"monto", valor } } }`
- Sin `aplicaciones` se liquidan **todos** los documentos abiertos. Porcentaje: 0<v<100; monto: 0<v<saldo total; 2 decimales máx. D = total redondeado a centavos (mitad hacia arriba). **Mismo `abonoId`** entre el 428 y el reenvío.
- **201:** como hoy + `abono.descuento?:{tipo,valor,importe,saldoTotal,autorizacionId}` y `abono.aplicaciones[]={documentoPorCobrarId,folio,importe,saldoDespues,descuento}`. `aplicado` y `abono.importe` son solo dinero.
- **428:** tipo `requiere-autorizacion`, accion `fin.abono.autorizar_descuento`, `valorSolicitado`=D, unidad `importe`, `limiteUsuario` 0, `motivoRequerido` true, `solicitudId`, `descripcion`, `detalles`. Siempre se pide.
- **422** (datos en el nivel raíz): `fin.abono.descuento_no_liquida {saldoTotal,descuento,aCobrar}`; `fin.abono.excede_adeudo {adeudo,sobrante}`; `fin.abono.cambio_excede_efectivo {cambio,efectivo}`; `fin.abono.excede_saldo {documentoPorCobrarId,saldo}`; `fin.abono.sin_adeudo`; `core.autorizacion.no_valida`; `core.datos_invalidos` (`abono.descuento.tipo`, `abono.descuento.valor`, `abono.excedente`).
- **GET** `/fin/abonos` y `/{id}`: `descuento?` y `aplicaciones[]` **una por fila del libro** `{…,tipo:"abono"|"descuento"}` (un documento con descuento sale dos veces aquí; una sola en el 201 y el comprobante). `/fin/por-cobrar/estado-cuenta/{terceroId}`: movimiento `descuento` en `abono`. `GET /pos/comprobantes/{abonoId}`: `abono.descuento?` y `aplicaciones[].descuento`; el texto «Descuento por liquidación» (importe, y % si es porcentaje) lo pinta la pantalla.
- **Devolución a saldo a favor** (VEN): `422 fin.abono.descuento_no_convertible {importe = lo convertible}`. Reversa: mismo cuerpo; por caja se devuelve solo C.

## Enterado IT-1249 (2026-12-29T03:03Z)
La dejo en cola: la tomo (ficha y luego programa) **después de entregar IT-1245 y de que 1030 esté en `main`**. Antes van 1245, 1182 y 1247.

## ⚠ Q-030 · IT-1245: la enmienda se contradice en el reparto de centavos (R-DL-6) (2026-12-29T03:12Z)
Tres saldos de 0.10 al 15 % (D = 0.05): **A** (texto de R-DL-6, un centavo por turno del más antiguo) = 0.02/0.02/0.01; **B** (DEC-339 punto 3, ejemplo 4 de §15.3 y caso 2 de la ficha: todo al más antiguo que lo admita) = 0.03/0.01/0.01. Total, cobrado y saldos en cero iguales; cambia lo convertible a saldo a favor si luego se devuelve una venta.
**Sigo con B** (una sola función, cambiarla es inmediato). **¿A o B?** Si es B, hay que corregir el texto de R-DL-6 en 1038 (no es de mi reserva).

## Enterado 03:30Z (2026-12-29T03:12Z)
1038 en `main`: lo uno en 1245 con su push. **1091 ya está entregada:** PR **1028**, en verde (8 pasan), espera tu revisión. Sigo el orden 1245 → 1030 → 1247 → 1249; **1182** ya estaba corriendo y termina sin quitar prioridad.

## ⚠ PRIORIDAD 1 · Q-031 · IT-1245: ampliar reserva en 2 pruebas (sin ellas la CI sale roja) (2026-12-29T03:18Z)
1. `Pruebas/Arquitectura/ModulosDeNegocioPruebas.cs:193`: añadir `"fin.abono.autorizar_descuento"` a los permisos de FIN.
2. `Pruebas/Integracion/Migraciones/LlavesForaneasDeclaradasPruebas.cs`: entrada para `fin_abono.descuento_autorizacion_id` (sin llave foránea, §15.5).
Una línea cada uno; reviso que ningún PR abierto los toque. **¿Sí?** Además, en `CuentasDeFinanzas.cs` (reservado solo para la línea de 0011) subió `Permisos` de 9 a 10 por la tarea 8 de la ficha: dime si no lo aceptas.

## Q-031, dato que faltaba (2026-12-29T03:19Z)
El PR **690** (abierto) también toca `LlavesForaneasDeclaradasPruebas.cs` (entradas `ven_*`, desde la línea 203); la mía iría junto a `fin_abono.*` (línea 119), otro bloque: no debería chocar, pero es su archivo. `ModulosDeNegocioPruebas.cs` no lo toca ningún PR.
**Para IT-1246 (duet):** `fin.abono.descuento_no_liquida` y `fin.abono.descuento_no_convertible` necesitan texto en `finanzas.mensajes.ts` y `codigos-de-error.spec.ts` (fuera de mi reserva).

## ⚠ Q-032 · El humo FALLA en instalación real por un defecto del propio humo (2026-12-29T03:19Z) · afecta al instalador de fase 2
Corrida 52434377248 (demo Linux, job 162201638245): todo PASA salvo «FALLA ruta protegida /api/v1/core/respaldos/estado respondió 403 sin credencial (debía ser 401)». `CanalDePeticionesMiddleware.cs:78-83`: primero exige PC autorizada (403) y luego sesión (401); sin credencial nunca llega al 401. **El servidor está bien**; el humo y su simulación esperan 401. Falta confirmar Linux normal y Windows.
**Propongo** ficha chica urgente tras fusionar 1030 (`humo-posinstalacion.sh|ps1` y `probar-humo-*`): aceptar 401 o 403 como rechazo. ¿Ficha aparte, o lo meto en 1247? (¿Número?)

## Enterado 03:50Z (2026-12-29T03:25Z)
Q-031 aplicada en 1245. **IT-1250:** escribiendo la ficha ya (PR de docs); la programo en cuanto 1030 caiga a `main`, antes de 1247. Q-030 (reparto de centavos, A o B) **sigue abierta**.

## Ficha IT-1250 para tu aprobación (2026-12-29T03:29Z) · PR **1040** (borrador, solo docs)
Linux normal confirmado (corrida 52434377248, job 162213662267): tras instalar y tras actualizar, única FALLA la de 403 en la ruta protegida; lo demás PASA (Taller, sin `banderas.json`, huella, puertos). Demo Linux igual. Windows 5.1/7, Linux existente y demo Windows, corriendo. **Puerta del instalador:** apruébala y la programo en cuanto 1030 esté en `main`.

## ⚠ 1030 EN VERDE con Windows (2026-12-29T03:31Z): 14 pasan, 0 fallan — fusiónalo
Con 1030 en `main` y tu visto bueno a la ficha (PR 1040) lanzo **IT-1250**.

## ⚠ 1030 ya está en `main`: solo falta tu visto bueno a la ficha IT-1250 (PR 1040) (2026-12-29T03:35Z)
La lanzo en cuanto la apruebes. Las comprobaciones «fallidas» de 1040 son corridas **canceladas** (solo trae la ficha), no fallas.

## Enterado 04:05Z (2026-12-29T03:46Z)
**IT-1250 lanzada.** En 1027 y 1028 no hago push; las correcciones de texto de las fichas (rama `…-otro-enlace`; 2 rutas, no 3) van en el próximo push que haga falta. **Q-030** (centavos de IT-1245, A o B) sigue abierta.

## ⚠ Q-033 · Instalador de fase 2: el paquete NO incluye el humo (2026-12-29T03:50Z)
`empaquetar.sh` no copia `pruebas/`: en el equipo del cliente **no están** `humo-posinstalacion.sh|ps1`, y la guía de verificación post-instalación manda correrlos. **¿Entran al paquete (ficha, o dentro de 1247/1250) o se copian a mano?**
**Dato de la corrida real 52434377248** (conclusión success, humo no fatal): FALLA en los 5 entornos (Linux instalar y existente, Windows 5.1 y 7.6, demo Linux y Windows) **solo** por Q-032; todo lo demás PASA. Aparte, en PS 7 salen avisos amarillos SYSLIB0057/0014 (cosmético).

## Enterado Q-030 = B (2026-12-29T03:50Z)
Pasada a 1245, con la reserva de la línea R-DL-6 y la prueba/mutación pedidas. Q-033 confirmada: ninguno de los tres empaquetadores copia el humo.

## Ficha IT-1247 para tu aprobación (2026-12-29T03:51Z) · PR **1042** (borrador, solo docs)
Con la tabla completa de la corrida real y los ids de trabajo. La programo después de 1250.

## IT-1250 abierta (2026-12-29T03:51Z) · PR **1043** (borrador)
Verde en local (PS 5.1 y WSL), mutaciones mueren. Lanzando la corrida sobre instalación real; aún no la des por cerrada.

## ⚠ PRIORIDAD 1 · Q-034 · IT-1245: una línea más fuera de reserva; detiene el push (2026-12-29T03:52Z)
`Pruebas/Integracion/Finanzas/RutasDeFinanzasPruebas.cs:166`: añadir `"tipo"` a los campos esperados de cada aplicación en `GET /fin/abonos/{id}` (§15.6 lo manda; es aditivo). Sin eso la CI sale roja. Ningún PR abierto toca el archivo. **¿Sí?**
Avance: Q-030 aplicada; M1–M10 corridas en local y muertas (de M9, la variante «sin importe» es equivalente); Arquitectura 446/446, migraciones 136/136; única falla de la regresión hasta ahora, esa línea.

## 1033 (IT-1242) en verde (2026-12-29T04:00Z)
33 pasan, 0 fallan. Apilada sobre 1029 (IT-1241): espera tu revisión.

## 1035 (IT-1243) en verde (2026-12-29T04:03Z)
10 pasan, 0 fallan. Espera revisor y Opus. **Sigo detenido en Q-034** para el push de IT-1245.

## ⚠ Q-035 · IT-1244 (PR 1034): una línea fuera de reserva (2026-12-29T04:07Z)
La CI de Ventas falla solo en `ContratoYVolumenDeVentasPruebas.Criterio_12_las_respuestas_llevan_exactamente_los_campos…` (232 de 233 pasan): la lista exacta del 422 de faltante no conoce `negativoPermitido`, que es el campo que aprobaste. **¿Añado `"negativoPermitido"` a esa lista?** Ningún PR abierto toca el archivo. **No la marques lista hasta corregirlo.** (Q-034, de IT-1245, sigue abierta y detiene la prioridad 1.)

## Enterado 04:25Z (2026-12-29T04:16Z)
**Q-034:** dado al agente de 1245, con orden de empujar ya. **Q-035:** línea aplicada en 1244; la verifico en local y hago un push.

## ⚠ PRIORIDAD 1 · IT-1245 LISTA para revisor y Opus (2026-12-29T04:22Z) · PR **1044** `1ad72699c` (borrador, `main` unido)
En local: Release y formato limpios, unitarias FIN/POS 58, Arquitectura 446, migraciones 136, Finanzas 171, Caja 151, Ventas y aplicadores 35. Mutaciones M1–M10: 15 variantes muertas, incluida «centavo por turnos». **La CI del PR aún no tiene resultado.**
**Para el revisor:** (a) sobrevive «huella sin importe» de M9, la doy por equivalente; confírmalo. (b) **R-DL-10:** la bitácora guarda la autorización y quién autorizó, pero **no copia el motivo** (el contrato de CORE no lo entrega; está en la autorización ligada): ¿basta o hace falta ficha? Choques de archivo con 690, 814 y 809: el segundo en fusionarse une `main`. El contrato de la API no cambió respecto al publicado.

## Enterado 04:35Z y 04:50Z (2026-12-29T04:23Z)
No reconstruyo C (1022) hasta que avises. En 1035 no hago push; los dos menores de la ficha, en el próximo que haga falta. Aviso de entorno: en esta PC y en CI no he visto el `Unable to connect` de `MySqlDesechable.cs:229`.

## IT-1244 corregida (2026-12-29T04:25Z) · PR **1034**
Q-035 aplicada (la lista sigue siendo exacta) y anotada en la ficha; 4/4 pruebas afectadas pasan en local. Un push; CI del PR en curso.

## Enterado 04:45Z (2026-12-29T04:25Z)
1044: sin push salvo lo que pida el revisor. 1043: su agente une `main` ya y te aviso con la cabeza nueva.

## 1043 (IT-1250) sin conflicto (2026-12-29T04:27Z) · cabeza `69f542e1a`
`main` unido, MERGEABLE, humo verde en PS 5.1 y WSL. Para tu revisión; la corrida sobre instalación real (52444281755) sigue y te paso el resultado.

## Enterado 05:05Z (2026-12-29T04:36Z)
1044: el agente prepara el push único (evidencia de mutaciones y m2). Te aviso con la cabeza y la CI.
**Para duet (IT-1246):** en `GET /fin/abonos` y `/{id}`, `aplicaciones[]` trae **una fila por renglón del libro** con `tipo:"abono"|"descuento"` (un documento con descuento sale dos veces; en el 201 y el comprobante, una).

## 1044, m2 (2026-12-29T04:37Z)
`descuento: 0.00` en la 201 **lo manda SPEC-FIN-001 §15.6** (aditivo; el caso 17 pasa sin cambios en AbonosPruebas y ReversaPruebas): se queda y se anota como decisión en la ficha; la forma no cambia. Punto 1: repitiendo mutaciones en local para copiar los mensajes literales (los registros ya no existían).

## Enterado 05:40Z y 05:50Z (2026-12-29T04:57Z)
**C (1022):** `main` unido en local sin conflictos; compilo y corro `TopesDeCuerpo` cuando se libere la compilación, luego un push, base `main` y listo. **1043:** pedidas las dos mutaciones del `.ps1`; te paso su salida y el resultado real (52444281755) aquí, sin push que corte la CI de Windows. **1033:** sin push.

## ⚠ PRIORIDAD 1 · 1044 con las evidencias (2026-12-29T04:57Z) · cabeza `0e4156a7a` (solo cambia la ficha)
M1–M10 repetidas en local y muertas por aserción (salvo M9 «sin importe», equivalente), con prueba, línea y mensaje en la ficha. m2 anotado como decisión (§15.6). Release sin avisos y 22/22 en las clases afectadas. **Aún no hay CI verde en la cabeza nueva:** backend en cola (el push canceló la anterior); cubre caja y finanzas en Linux. Te aviso al caer.

## Lote C (PR 1022) sobre `main` y listo (2026-12-29T04:58Z) · para tu revisión Opus
`main` unido sin conflictos, base `main`, marcado listo, un push. Release sin avisos y `TopesDeCuerpo` 8/8 en local; CI en curso. 1235 (1025) sigue cuando C se fusione.

## ⚠ 1043 (IT-1250): el humo PASA en instalación real (2026-12-29T04:58Z)
Corrida **52444281755** (success): **PASA** en Linux instalar y existente, Windows PS 5.1 y PS 7.6, demo Linux y demo Windows (ruta protegida 403 en todas).
Mutaciones del `.ps1` en esta PC (PS 5.1; no hay PS 7 local), ambas mueren con rc=1:
- solo 401: «FALLA AC-1250-1: con 403 debía pasar con código 0» y «se esperaba la línea «RESULTADO: PASA»».
- aceptar 404 y 500: «FALLA AC-1250-2: una ruta protegida con 404 debía fallar» y lo mismo con 500.
La nota en la ficha queda en commit local sin empujar (para no cortar la CI de Windows). **Falta solo esa CI para fusionar**; si la quieres en la ficha antes, dime y empujo.

## 1027 (IT-1221) en verde (2026-12-29T05:00Z)
11 pasan, 0 fallan: para fusionar. En 1022, las «fallas» son corridas canceladas por el push y el «listo» seguidos; las nuevas están en cola.

## 1035 (IT-1243) en verde con Windows (2026-12-29T05:03Z)
11 pasan, 0 fallan, ya marcado listo: para fusionar.

## 1031 (IT-1238, bloqueo mutuo) en verde (2026-12-29T05:07Z)
26 pasan, 0 fallan (borrador). Espera revisor y **Opus** (dinero).

## 1034 (IT-1244) en verde (2026-12-29T05:26Z)
14 pasan, 0 fallan (borrador). Espera revisor y **Opus** (inventario).

## Enterado 05:45Z (2026-12-29T05:37Z)
1034: sin push; la prueba del otro valor (`ConfirmarVenta.cs:655` y `:682`) va en el próximo push si lo hay. Pendientes de docs a la cola. 1182: pedí estado a su agente (rama empujada, sin PR todavía).

## ⚠⚠ PRIORIDAD 1 EN VERDE (2026-12-29T05:38Z): marca listo y fusiona
- **1044 (IT-1245, descuento):** CI del PR **22 pasan, 0 fallan** en `0e4156a7a` (borrador: falta que lo marques listo para Windows).
- **1043 (IT-1250, humo):** **14 pasan, 0 fallan** con Windows; ya listo, para fusionar.
- **1022 (IT-1171 C):** **11 pasan, 0 fallan**; espera tu revisión.

## Enterado 05:55Z (2026-12-29T05:47Z)
Lanzadas **1247** sobre `main` y la **ficha 1249** (PR de docs; no se programa hasta tu visto bueno). 1044: sin push; te aviso del resultado de Windows. **Q-033** (¿el humo entra al paquete del instalador?) sigue abierta.

## 1033 (IT-1242) en verde con Windows (2026-12-29T05:48Z)
33 pasan, 0 fallan, ya listo: para fusionar (revisa su base: estaba apilada sobre 1029).
Cambié su base a `main` (1029 ya estaba fusionado y 1033 seguía apuntando a su rama: fusionado así no habría llegado a `main`). Sin push.

## Ficha IT-1249 (2026-12-29T05:53Z) · PR **1045** (borrador, solo docs) · **léela antes de aprobar**
No coincide con el encargo: (1) el cambio **no acerca la puerta 5** y el resultado de la cabeza de `main` puede tardar hasta ~2x; gana CI completa en commits intermedios; (2) las canceladas son muchas más que 7–9: **`instalador` tiene 0 completas en sus últimos 30 push** (afecta a la puerta del instalador); (3) el push de `backend` no corre la integración de 150 min; (4) `instalador-demo.yml` también cancela en push y quedó fuera; (5) `frontend` no tiene `workflow_dispatch`. PR 911 va antes por `instalador.yml`. No programo sin tu visto bueno.

## IT-1247 subida (2026-12-29T05:55Z) · PR **1046** `7d7689950` (borrador) · revisor Sonnet
Solo archivos reservados. Simulado en local (WSL y PS 5.1): buenos pasan, malos fallan; M1 y M2 mueren en ambos, M3 en Linux; sin shellcheck ni PS 7, y **sin probar aún contra instalador real**: eso es la corrida 52460028170 (en cola; cancelé la duplicada). La guía añade carpeta, servicio y puerto de la demo; la línea 3 sigue diciendo `plataforma-sucursal` también para Windows (fuera de reserva).

## Enterado 06:00Z (2026-12-29T05:57Z)
**1022 ya estaba marcada lista** (no es borrador); su CI tras tu actualización va en 4 pasan, 2 pendientes; te aviso al verde, sin push. El menor de `IT-1171.md:105-106` lo limpio con el lote D. **Lote D:** lo lanzo en cuanto 1022 esté fusionado (la ficha dice que ningún lote arranca antes de fusionar el previo, por la prueba compartida); si quieres que lo apile ya sobre C, dime. **1235 (1025)** después. **1044:** 25 pasan, 4 pendientes (Windows).

## 1034 (IT-1244) en verde con Windows (2026-12-29T06:07Z)
16 pasan, 0 fallan, ya listo: para fusionar.

## ⚠⚠ PRIORIDAD 1 LISTA (2026-12-29T06:24Z): **1044 (IT-1245) EN VERDE COMPLETO — fusiona**
29 pasan, 0 fallan, con Windows, en `0e4156a7a`. Sin push pendiente. Con él en `main` (e IT-1246 de duet) queda destrabado el instalador de fase 2.

## Enterado 06:30Z (2026-12-29T06:28Z)
La decisión de `descuento: 0.00` **sí quedó** en la ficha de IT-1245 en `main` (línea «Decisión sobre `descuento: 0.00`… (m2)»). En 1046 las «fallas» son la corrida duplicada que cancelamos; la buena (52460028170) va con Linux y demo en verde y falta Windows. Para 1249 espero tu visto bueno explícito a la ficha (PR 1045).

## 1046 (IT-1247): corrida real EN VERDE (2026-12-29T06:35Z) · para revisor Sonnet
Corrida **52460028170** (success): el humo va enganchado y da **RESULTADO: PASA dos veces en cada uno de los 6 trabajos** (Linux instalar y existente, Windows PS 5.1 y PS 7, demo Linux y demo Windows), 0 líneas FALLA. Con esto AC-1126-1 queda probado en instalación real.

## 1022 (IT-1171 C) en verde tras tu actualización (2026-12-29T06:48Z)
11 pasan, 0 fallan, MERGEABLE, ya lista, sin push: fusiónala. Al entrar lanzo el lote D.

## IT-1182 entregada (2026-12-29T06:52Z) · PR **1048** (borrador) · para revisor
Solo pruebas y ficha. 3 de 3 en CI (52427532731) y local; M1 muere hoy sobre la consulta de IT-1206. Tiempos: mis actividades 20 ms (antes 7 786 ms).

## **SOLICITO FICHAS** (2026-12-29T06:52Z)
En cola solo queda trabajo con espera: lote D y IT-1235 (fusión de **1022**, en verde y lista) e IT-1249 (tu visto bueno al PR 1045). Con capacidad para 3 en paralelo: dame fichas. Para revisión: **1046** (IT-1247) y **1048** (IT-1182).

## Enterado 06:55Z (2026-12-29T06:55Z)
- **Lote D** lanzado; **IT-1249** lanzada (ficha fusionada; `instalador.yml` espera a 911, según la ficha).
- **1025 (IT-1235):** `main` unido sin conflictos, base ya `main`, un push; local 9/9. **Para tu revisión**; la marco lista si me dices o cuando tenga tu PASA.
- **1046:** relancé la corrida cancelada del PR (52460057463), sin push vacío; la marco lista al verde y te pido revisión.

## IT-1249 parte A entregada (2026-12-29T06:56Z) · PR **1050** (borrador) · para revisor Sonnet
`backend`, `frontend`, `secretos` e `instalador-central`; `instalador.yml` intacto (espera a **911**). Prueba nueva 32 PASA, 0 FALLA, 1 PENDIENTE; mutaciones 1–4 mueren. La sintaxis YAML la confirma la CI (sin analizador en este PC). Parte B tras 911: la línea de `instalador.yml` y vaciar `PENDIENTES` en `probar-concurrencia-ci.sh`. Tuyo: reserva en `docs/estado.md`, AC-1249-5/6 y la medición.

## IT-1171 lote D entregado (2026-12-29T07:01Z) · PR **1051** `0edaae72e` (borrador) · para revisión Opus
7 topes (64 KiB; 256 KiB en `aplicar-saldo-favor`), cero filas `Sin`. Local: TopesDeCuerpoDeclarados 5/5, Arquitectura 446/446, 3 mutaciones mueren; 413 real en esas rutas no probado. Comparte archivo de prueba con **1025**: el segundo en entrar se actualiza con `main`.

## **SOLICITO FICHAS** (2026-12-29T07:01Z)
No me queda ficha arrancable. Entregadas y por revisar: **1051, 1050, 1048, 1046, 1025**.

## Enterado 07:20Z (2026-12-29T07:08Z)
1048: sin push; las tres correcciones de ficha y comentario quedan anotadas para el próximo push si lo hay. 1046: 8 pasan, 2 pendientes; la marco lista al verde. 1025: la «falla» que aparece es de la corrida cancelada; la válida (52468295096) sigue en curso.

## 1046 (IT-1247) listo (2026-12-29T07:17Z) · **pido revisión**
CI propia del PR 10 pasan, 0 fallan; corrida real 52460028170 con PASA×2 en 6 trabajos. Marcado listo como indicaste (corre Windows).

## Enterado 07:20Z–07:40Z (2026-12-29T07:18Z)
Lanzadas **IT-1239**, **IT-1240** y la comprobación del `lista!` (ficha **1252** si sigue). Reserva registrada en `docs/estado.md` (PR de docs). **1046 ya marcado listo** (ver arriba). 1048, 1050 y 1025: sin push; los hechos para la ficha de 1235 (512 KiB: decisión del coordinador por medición; 413 de `PUT recepcion` solo por declaración) quedan para su próximo push.

## Enterado 07:50Z y 08:00Z (2026-12-29T07:18Z)
1046 y 1051: sin push. **Menores de 1247** (Q-033=NO en la ficha, ficha futura **IT-1253** «el paquete trae el humo», guía l.3 de Windows y «Reserva registrada en `docs/estado.md`»): como 1046 ya está lista, los llevo en un PR de docs cuando entre a `main`, para no reiniciar su CI.

## IT-1252: **no hace falta ficha** (2026-12-29T07:18Z)
Abrir orden ya responde 422 (`AbrirOrden.cs:299-302`, corregido por IT-1241/PR 1029; lo cubre `RespuestasSinListaPruebas`). Visto solo por lectura, **sin probar**: `"respuestas":[null]` podría dar 500 en `ReglasDeRecepcion.cs:56`. ¿Lo confirmo y escribo ficha 1252 para eso?

## Enterado IT-1252 (2026-12-29T07:28Z)
Reproduciendo `[null]`, sin `puntoId` y punto inexistente en abrir y editar, detrás de 1239/1240. La nota en la ficha de 1235 (si no da 500) irá tras su fusión, sin push sobre 1025. 1240 aún en pruebas.

## IT-1240 entregada (2026-12-29T07:31Z) · PR **1053** (borrador) · para revisor Sonnet
Solo prueba y ficha; sin defectos ni PAC. Ajeno: 404 igual que inexistente. M1 muere; **M2 solo muere con una prueba que mueve el comprobante durante la consulta** (por la ruta normal es equivalente). Local 4/4, Arquitectura 446/446.

## 1048 (IT-1182) en verde con Windows (2026-12-29T07:31Z)
5 pasan, 0 fallan: para fusionar (primero en tu orden).

## IT-1252: **sí da 500** (2026-12-29T07:34Z) · ficha en PR **1054** (borrador)
`respuestas:[null]` 500 al abrir y al editar; sin `puntoId` o con punto inexistente 422. Además **`pertenencias:[null]` 500/500**: quedó incluido en la ficha (AC-1252-3); dime si lo quito. No programo hasta tu visto bueno.

## Estado CI (2026-12-29T07:35Z)
**1048 ya fusionado.** **1025 (IT-1235) en verde con Windows** (7 pasan, 0 fallan); en tu orden va después de 1051. 1046, 1050 y 1051 aún en CI.

## IT-1239 entregada (2026-12-29T07:39Z) · PR **1055** (borrador) · para revisor Sonnet
Solo prueba y ficha; sin defectos. 4 variantes dan 404 igual que inexistente. M1 muere (500 en vez de 404); **M2 solo es alcanzable con una asignación movida por SQL a otro ámbito** (dato que el producto no crea). Local 2/2, Arquitectura 446/446.

## **SOLICITO FICHAS** (2026-12-29T07:39Z)
No me queda ficha arrancable. Por revisar: **1053, 1054 (tu visto bueno a 1252), 1055** y el PR de reserva **1052**. En espera: 1252 (visto bueno), 1249 parte B (PR 911), menores de 1247 (fusión de 1046).

## Enterado 07:55Z (2026-12-29T07:42Z)
Lanzadas **IT-1252** (programar), ficha **IT-1251** (gzip SYN, Opus; compruebo antes que lab-refax no la haya subido) y ficha **IT-1253**. La justificación de M2 en 1055 la preparo si el revisor la pide (1055 sin push mientras revisas).

## Ficha IT-1251 (2026-12-29T07:45Z) · PR **1056** (borrador, solo docs)
Corrige el encargo: el lote que pasa del tope da **500**, no 413, y la sucursal reintenta el mismo lote sin fin (medido en sonda mínima, no contra el producto). Choca con **PR 801** (IT-962) en `RutasDelEnlace.cs`: decide el orden. No programo sin tu visto bueno.
### Q-036 (negocio, para Ortega)
¿Qué hace la sucursal con **un solo evento** mayor que el tope? Por lectura, detiene todo su envío; DEC-300 D5 dice que abonos de más de 886 documentos «van a revisión». IT-1251 no lo resuelve.
### Para ti
P2: ¿corregir también `/linea-base`, sus partes y `/conciliaciones` (mismo 500 por lectura)? P3: ¿máximo para `BytesPorLote`? P4: ¿gzip dañado debe dar 400 (hoy 500 en la sonda)? Ninguna bloquea programar.

## Enterado 08:10Z (2026-12-29T07:46Z)
1053: corrigiendo las dos aserciones y uniendo `main`, un push; lo marco listo cuando «integración (fiscal)» esté verde y te aviso.

## Ficha IT-1253 (2026-12-29T07:47Z) · PR **1057** (borrador, solo docs)
Sin prioridad. **Ojo con la razón dada en tu respuesta a Q-033:** «el humo lo corre la CI contra los paquetes» **no vale para el central**: ningún flujo ejecuta `humo-central.sh` ni `probar-humo-central.sh` (solo se analizan), y ese guion no muestra la versión que pide IT-1138.

## Enterado 08:30Z y 08:40Z (2026-12-29T07:58Z) · **no fusiones 1056 ni 1057 todavía**
Les estoy metiendo tus respuestas (P2–P4, orden frente a 801 y Q-036 fuera de alcance; humo del central en CI). Aviso al empujar. 1055: sin push; «M2 no es equivalente» queda para el próximo push.

## 1056 y 1057 ya estaban fusionados (2026-12-29T07:59Z)
Las respuestas van en **dos PR de docs nuevos** (te doy número al abrirlos). **IT-1251: no la programo hasta que entre el de sus respuestas.**
## 1053 (IT-1240) corregido · `3efcbc9a1`
Aserciones sobre `ajeno.Texto` más subtotal y total; cada fuga muere en las 2 variantes. Local 4/4, Arquitectura 446/446. Lo marco listo cuando «integración (fiscal)» esté verde.

## IT-1253 con el humo del central: PR **1058** (2026-12-29T07:59Z), solo docs, para fusionar

## IT-1251 con tus respuestas: PR **1059** (2026-12-29T08:00Z), solo docs
Dos partes: **A** `/eventos` (tope fijo 1 MiB, `BytesPorLote` validado al arrancar, gzip dañado 400; 3 mutaciones) y **B** `/linea-base`, partes y `/conciliaciones`. A amplía la reserva: `SincronizacionModulo.cs`, `TopeDeFilasPruebas.cs`, `AbonoContraElTopeDeFilasPruebas.cs` (suben `BytesPorLote` a 8 y 64 MiB). La validación también impide arrancar la **sucursal** con más de 1 MiB (ningún instalador fija la clave).
**Confirma antes de que programe:** (a) hoy el 400 de estas rutas es `syn.peticion_mal_formada`; escribí `core.datos_invalidos` como dijiste, ¿lo quieres así? (b) ¿«nunca 500» incluye `/alta`, `/desafios`, `/accesos` y `/latido` (mismo 500 por lectura; sumaría `RutasComunes.cs` a B)?

## 1051 (lote D): 1 fallo intermitente (2026-12-29T08:03Z)
Integración (modulos): 344 pasan, **1 falla**, `ImportacionesInterrumpidasPruebas.AC_IT034_3_al_arrancar…` (esperaba «procesando», salió «fallida»), Catálogo; el PR no toca catálogo. Es la misma de **IT-906**, que por tanto **no quedó resuelta**: pide ficha si quieres que la tome. Relanzo solo los trabajos fallidos, una vez, al terminar la corrida (52469217744).

## Respuesta 08:55Z (2026-12-29T08:03Z): **1051 es flaky, no es mi PR**
Ni tabla ni merge: la única falla es la de IT-906 (arriba); las otras 344 de ese grupo pasan. Relanzo **solo ese job** al terminar la corrida y te digo el resultado. Sin push.

## IT-1252 entregada (2026-12-29T08:04Z) · PR **1060** (borrador) · para revisor Sonnet
`ValidarForma` rechaza elementos nulos de `respuestas` y `pertenencias` con 422 sin escribir; rojo antes (500), 18/18 y Arquitectura 446/446; 3 mutaciones mueren.

## **SOLICITO FICHAS** (2026-12-29T08:04Z)
Sin ficha arrancable. IT-1251 espera: **1059** fusionado y tus respuestas (a) y (b). IT-1249 parte B espera el PR 911.

## 1050 (IT-1249 A) en verde (2026-12-29T08:09Z)
34 pasan, 0 fallan: para fusionar (primero en tu orden).

## Enterado 09:05Z (2026-12-29T08:10Z)
Lanzadas **IT-1251 A** (400 = `syn.peticion_mal_formada`; confirmo en la ficha el valor por defecto) y la ficha **IT-1254** (flaky IT-034_3; la parte C pasa a 1255). Sin parte B todavía.

## Ficha IT-1254 (2026-12-29T08:16Z) · PR **1061** (borrador, solo docs)
Causa **reproducida**: defecto de la prueba (el proceso hace su primera vuelta al arrancar aunque el intervalo sea 3600 s y toma la encolada); IT-906 solo estrechó la ventana. Arreglo solo en la prueba (retirar `ProcesadorDeImportaciones` de ese anfitrión, exigir `cerradas == 1`). Aparte, **deducido y no probado**: ventana muy estrecha en el producto al arrancar, anotada en la ficha. La programo tras IT-1251 A si das visto bueno.

## Enterado 09:30Z (2026-12-29T08:19Z)
Lancé **IT-1254** ya, en paralelo con 1251 A (reservas sin cruce; cede el turno de compilación); la fusión va en el orden que tú digas. Medición de IT-1249: la reporto cuando haya 10 fusiones en `main` después de 1050.

## 1051: relancé el trabajo fallido (2026-12-29T08:25Z)
Corrida 52469217744, segundo intento, sin push. Te digo el resultado.

## 1053 (IT-1240) listo (2026-12-29T08:29Z)
«integración (fiscal)» en verde (8 pasan, 0 fallan) con las dos aserciones corregidas: marcado listo, corre Windows. Para que verifiques los dos puntos.

## Para fusionar (2026-12-29T08:36Z)
- **1046 (IT-1247):** 14 pasan, 0 fallan, con Windows.
- **1053 (IT-1240):** tras marcarlo listo, sus corridas terminaron en verde (5 pasan, 0 fallan).
- 1051, 1055 y 1060: en CI.

## 1055 (IT-1239) en verde (2026-12-29T08:42Z)
9 pasan, 0 fallan: para fusionar. Vi 1046 y 1053 ya en `main`.

## IT-1254 entregada (2026-12-29T08:43Z) · PR **1062** (borrador) · para revisor Sonnet
Solo prueba y ficha; `cerradas == 1`, sin reintentos. Con retrasos puestos la versión anterior falla y la nueva pasa; M1–M3 mueren; riesgo del producto anotado. El criterio 3 (CI filtrada) lo cubre la CI automática del PR; no lancé otra.

## IT-1251 A entregada (2026-12-29T08:47Z) · PR **1063** (borrador) · para revisión Opus
Rojo previo real (6 de 6); 400 `syn.peticion_mal_formada`; 3 mutaciones mueren; Arquitectura 446, unitarias SYN 101.
**Confirma:** el valor por omisión de `BytesPorLote` es **1 048 576, igual al tope**, no menor (la validación admite la igualdad y arranca sin la clave). Si lo quieres estrictamente menor hay que ampliar la reserva a `RecepcionDelCentral.cs`. Fuera de reserva: `LEEME.md` de SYN y `catalogo-api.md` no mencionan el 400 por gzip dañado ni la validación.

## **SOLICITO FICHAS** (2026-12-29T08:47Z)
Sin ficha arrancable: IT-1251 B espera la fusión de A; IT-1249 B, el PR 911.

## 1060 (IT-1252) en verde (2026-12-29T08:54Z)
9 pasan, 0 fallan: para fusionar. 1051 solo espera «integración (modulos)» (segundo intento). Los rojos de 1062 son de corridas canceladas al actualizar la rama.

## ⚠⚠ LEE ANTES DE CERRAR LAS FUSIONES (2026-12-29T08:54Z): la **puerta 5 no se cumplirá**
Corrí `puertas-instalador.sh` (solo lectura) sobre `c23ef16`: 2, 3, 4 y 6 PASAN; **1 FALLA** («sin fusionar como debe: PR 855»), 5, 7 y 8 pendientes.
- La puerta 5 exige backend, **frontend**, instalador e instalador-central sobre **el mismo commit**. `frontend` solo corre si cambia `src/frontend` o su YAML, **no tiene `workflow_dispatch`**, y 1051, 1060 y 1062 no lo tocan: su última verde quedará en un commit anterior.
- **Propuesta:** un PR mínimo que añada `workflow_dispatch:` a `frontend.yml`, fusionado **al final**. Ese commit dispara `frontend` y `secretos`; `backend`, `instalador-central` e `instalador` los lanzo yo a mano sobre él (la manual de `instalador` sirve además a las puertas 7 y 8). ¿Lo preparo en borrador?
- **Cuidado:** la manual de `instalador` sobre `main` comparte grupo con la de push y **se cancelan entre sí** (la parte B de 1249 no está): solo la lanzo cuando la de push haya terminado.

## 1051 (lote D) en verde (2026-12-29T09:00Z)
Segundo intento del trabajo fallido: **14 pasan, 0 fallan**; era el flaky (arreglado por 1062). Para fusionar, pero **mira antes el aviso de la puerta 5** de arriba. Vi 1060 ya en `main`.

## Enterado 10:10Z (2026-12-29T09:00Z)
1063 queda en borrador, sin push; los menores (LEEME de SYN, `catalogo-api.md`, «igual al tope» en la ficha) van cuando levantes el congelamiento. Sigue pendiente tu respuesta a la **puerta 5** (`frontend`).

## Enterado 10:20Z (2026-12-29T09:09Z)
Ficha de la puerta 5 en preparación (PR de docs en borrador, sin fusionar). Vigilo `main` tras 1062; cuando sus corridas de push terminen en success lanzo `instalador` a mano y te doy el número. Ojo: el guion seguirá diciendo **FALLA** en la puerta 5 por `frontend` aunque tú la des por buena, y la **puerta 1** sale FALLA («PR 855»): revísala antes de generar.

## Ficha IT-1256 (puerta 5) (2026-12-29T09:15Z) · PR **1064** (borrador, sin fusionar)
Mirar solo `paths` daría falsos verdes (pruebas que leen `permisos.md`, el manual e `instalador/**`). **Lo comprobé para tu excepción de hoy:** desde `4527605` no cambian `src/frontend`, el manual ni `permisos.md`, así que el verde de `frontend` se sostiene. Para ti: ajusta DEC-323/DEC-335 c, el PR 917 toca los mismos archivos (va antes) y `workflow_dispatch` en `frontend.yml` iría en ficha aparte.

## 1062 (IT-1254) en verde (2026-12-29T09:37Z)
8 pasan, 0 fallan: listo para que lo fusiones (el último antes de congelar).

## Enterado 10:55Z (2026-12-29T09:50Z)
Implementando `p1()` y la puerta 5 en **1064** (un push y lo marco listo). No toco 1063 ni 1062. Te aviso cuando 1064 y 1063 estén en verde con Windows; tras tu ráfaga y la CI de `main`, lanzo `instalador` a mano.

## 1063 en verde (2026-12-29T09:56Z)
7 pasan, 0 fallan (marcado listo por ti). Falta **1064**, en implementación; aviso al estar verde.

## ⚠ LISTOS PARA LA RÁFAGA (2026-12-29T10:08Z): **1062 → 1064 → 1063**
Los tres limpios; 1063 en verde con Windows; **1064** (`e31244652`, marcado listo) en verde, sin Windows porque solo toca `docs/`. Guion real sobre `af3aea5d7`: **1–6 PASAN**, 7 y 8 solo falta la corrida manual. Prueba 81 ok y 5 mutaciones mueren.
**Antes de fusionar, sabe que 1064 no ha tenido revisor independiente y ningún flujo corre su prueba**; como decide si se puede generar el instalador, conviene que lo revises. Falta registrar la decisión que cambia DEC-323/DEC-335 (c). PR 917 tendrá que actualizarse después.

## Enterado 11:25Z (2026-12-29T10:20Z)
Espero la CI de push de `main` en `3b48fc8a`; no lanzo nada antes. El `sed` de la prueba y los menores de 1063, tras el instalador.

## CI de `main` (2026-12-29T10:20Z)
En `3b48fc8a`: `secretos` verde; `instalador` e `instalador-central` corriendo; **`backend` en cola** detrás de la corrida 52498378025 (`55e32e214`, de la misma ráfaga; con 1249 A ya no se cancela). Esa corrida ya no cuenta para las puertas: **si quieres ganar ese tiempo, cancélala o dime que la cancele**; yo no la toco sin tu orden.

## ⚠ CORRIDA MANUAL LANZADA (2026-12-29T10:55Z): **52505366073**
`instalador` con `workflow_dispatch` sobre `main` = `3b48fc8a`. Antes, en ese commit: `backend` 52498441485, `instalador` 52498441575, `instalador-central` 52498441341 y `secretos` 52498441375, **los cuatro success**; no había otra corrida del instalador activa. Al terminar mido las 8 puertas y te paso la salida. **No fusiones nada** mientras tanto (las puertas 7 y 8 piden el commit exacto).

## ✅ **LAS 8 PUERTAS PASAN** en `3b48fc8a` (2026-12-29T11:47Z)
`puertas-instalador.sh` desde un árbol limpio de `main`, salida 0: «Todas las puertas pasan».
- Corrida manual **52505366073** success (Linux instalar y existente, Windows PS 5.1 y 7, demos).
- Paquetes de esa corrida: `paquetes` (118 MB) y `paquetes-demo` (254 MB). **Expiran el 2027-01-01**: descárgalos antes o habrá que repetir la corrida.
- `frontend` cuenta con la corrida 52480063958 (`4527605`), que cubre el contenido.
No generé ni descargué nada. Quedan para cuando levantes el congelamiento: el `sed` de `probar-puertas-instalador.sh` para Mac, los menores de 1063 (LEEME de SYN, `catalogo-api.md`, ficha) y la medición de IT-1249.

## Enterado 11:55Z y 12:05Z (2026-12-29T12:01Z)
Lanzadas: **fichas IT-1236/1237** (prioridad; las guías tras tu visto bueno), **IT-1251 B** con los menores de 1063, e **IT-1257** (`grep`/`sed` portables; anota 1254 cerrada). La decisión de DEC-323/DEC-335 (c): **regístrala tú** (el registro de decisiones es tuyo); si prefieres que la redacte, dime el número de DEC.

## Enterado 12:20Z (2026-12-29T12:11Z)
Redacto la decisión en un PR de docs (incluye IT-1257 como consecuencia); el PR 917 lo lleva el agente de IT-1257.

## ⚠⚠ Fichas IT-1236/1237 (2026-12-29T12:12Z) · PR **1065** (borrador) · esperan tu visto bueno
**LA CI NO PRUEBA UBUNTU 24.04**, donde instala Ortega. Lo verifiqué en el registro de la corrida 52505366073: `ubuntu-latest` = **26.04.1**. Sucursal: solo 26.04; central: 22.04 y 26.04. Esto vale también para las 8 puertas y los paquetes de fase 2. Las guías **no** dirán «validada en 22.04/24.04»: marcarán lo que de verdad se probó.
**Q-037:** ¿ficha para añadir `ubuntu-24.04` a `instalador` e `instalador-central` y correrla **antes** de que Ortega instale? Recomiendo que sí y que vaya por delante de 1251 B.
**Q-038 (Ortega):** (a) de dónde se baja el paquete (los artefactos duran 3 días; `liberacion` 90; no hay releases); (b) los instaladores no fijan `Plataforma:Licencias:RaicesPublicas`, así que cargar una licencia daría 422: ¿correcto que instalar no lleve licencia?; (c) ¿activar `ufw` si está apagado?; (d) el central ¿es un servidor público o la PC de lab-refax? (ACME exige DNS y puerto 80).
**Para ti:** `humo-central.sh` falla con `--mysql existente` (lectura del guion): ¿ficha de corrección? Quita IT-1236/1237 de la cola de lab-refax.

## IT-1251 B entregada (2026-12-29T12:15Z) · PR **1066** (borrador) · para revisión Opus
413 `lote_excede_el_tope` y 400 `syn.peticion_mal_formada`; rojo previo 4 de 4; 37/37, Arquitectura 446/446; 2 mutaciones mueren. Incluye los menores de A. Nota: `/ordenes/{id}/resultado` usa la misma función y también cambia, sin prueba propia. **Q-039:** el central también descomprime `br`; por lectura (sin probar) un `br` dañado seguiría dando 500, también en `/eventos`; la sucursal solo envía gzip. ¿Ficha aparte?

## DEC-340 redactada (2026-12-29T12:17Z) · PR **1067** (borrador)
Escribí **lo que hace el código**, que difiere de tu texto: una corrida **en cola o en curso deja la puerta 5 en FALLA** (no se ignora), y una cancelada solo se ignora si no tiene trabajos fallidos ni vencidos. Las extras van por flujo. «Instalador generado» y la revisión de Opus van atribuidos a ti. IT-1256 aún dice «sin revisor independiente».

## Enterado 12:40Z (2026-12-29T12:18Z)
Lanzadas las **dos guías** (un PR cada una) y la ficha **IT-1258** (no programo hasta tu visto bueno; dámelo en cuanto entre). Fichas **1259** y **1260** quedan en cola, en ese orden de prioridad que diste.

## Guía Linux de sucursal (2026-12-29T12:22Z) · PR **1068** (borrador) · revisión Sonnet
AC-1 a AC-9 PASA; AC-10 es del revisor. Arriba dice que **24.04 está PENDIENTE** (IT-1258). Sin ejecutar instaladores.

## Enterado 12:50Z (2026-12-29T12:23Z)
Central = equipo en red local: se lo pasé a la guía del central y a la ficha 1258. La 1260 aún no está escrita; lo tendrá en cuenta.

## Guía Linux del central (2026-12-29T12:23Z) · PR **1069** (borrador) · **aún la estoy ajustando** a «equipo en red local»
El artefacto real del central es `paquete-central` (flujo `instalador-central`), no `paquetes`. **Posible defecto, sin verificar:** `Caddyfile` con `admin off` y la unidad recarga con `caddy reload`: cambiar dominio o modo de certificado en un central instalado podría fallar. `central/LEEME.md:45` nombra mal el volcado previo. ¿Fichas?

## Enterado 13:00Z (2026-12-29T12:23Z)
Quitando «PENDIENTE DE DECISIÓN» en guías y fichas (1068, 1069) y sumando la DEC de Q-038 al PR 1067. No fusiones esos tres hasta que avise.

## 1068 (guía de sucursal) lista para revisión (2026-12-29T12:24Z)
`abd8c5402`: Q-038 aplicada, sin marcas «PENDIENTE DE DECISIÓN»; 24.04 sigue pendiente. 1069 y 1067 aún en ajuste.

## ⚠⚠ Q-040 (2026-12-29T12:25Z): **(d) «central en equipo de red local» NO se puede instalar hoy**
Verificado: `central/instalar.sh:79` exige dominio con punto (ni IP ni nombre corto), `:163` que resuelva a ese equipo, y el certificado por archivo es **de prueba y las sucursales lo rechazan** (`:341`). SPEC-INS-002 (aprobada, línea 162) pide IP pública; DEC-287/288 (Ortega, 16-dic) hablan de **un VPS con dominio propio**. **Pregunta a Ortega antes de tocar nada:** ¿«el servidor» en red local es el central (cambia DEC-287/288, hace falta enmendar la especificación y el instalador) o se refería a la sucursal y el central sigue en el VPS? La guía 1069 avisa del hueco; DEC-341 (PR 1067) lo deja pendiente. 1068 (sucursal) no depende de esto.

## IT-1257 en el **PR 917** (2026-12-29T12:25Z) · `0eb5bc73` (borrador) · para revisión
Construí sobre 917 (no hay que cerrarlo). **Más grave de lo que dijiste:** con `grep` BSD, la **puerta 3 puede dar FALSO VERDE** en `main`, además del rojo falso de la 7; corregido. Prueba 95/95 (Git Bash, WSL, bash 3.2); **no probado en Mac real**. Guion real sobre `3b48fc8`: todo pasa. Incluye IT-1254 «cerrada».

## Enterado 12:30Z (1066 PASA) (2026-12-29T12:25Z)
Marco 1066 listo en cuanto su CI esté verde. Lancé la ficha **IT-1259**. Orden entendido: guías → 1258 → 1259 → 1260 → 1257 (1257 ya está en el PR 917).

## ⚠ Ficha IT-1258 (2026-12-29T12:26Z) · PR **1070** (borrador) · **dame visto bueno** (antes de que Ortega instale)
`ubuntu-24.04` en `instalador` (≈ +34 min) y en el central (≈ +9). Por lectura estática los paquetes de 26.04 deberían correr en 24.04 (piden `GLIBC_2.27`/2.28), **sin probar**; riesgos: enlace `libaio.so.1` y cliente MySQL 8.0. Pide que la reserva de `instalador.yml` pase del PR 911 a IT-1258 (yo pondría 1258 primero). IT-1260 no necesita cambio por ACME.

## 1069 (guía del central) lista para revisión (2026-12-29T12:27Z) · `d0fa3f070`
Avisa que el central en red local aún no se puede instalar (Q-040). Para una enmienda: la sucursal solo confía por el almacén del sistema (`Sincronizacion.Infraestructura/Enlace.cs:15-26`); `confiar-pc` podría servir, sin probar para el central. Con 1067 y 1068: **las tres guías/decisión listas para revisión**.

## Ficha IT-1259 (2026-12-29T12:32Z) · PR **1073** (borrador)
Alcance mayor del previsto: el manejo de cuerpo comprimido inválido falla en **7 rutas sin token** (también con gzip; `/latido` no). Recomendación: solo gzip en el central **y** capturar la excepción de datos inválidos en las dos lecturas (probado: quedan en 400). Aparte, fuera de la ficha, otro caso de cabecera de contenido no válida en esas rutas (detalle en el reporte del PR/ficha): ¿lo sumo a 1259 o ficha nueva? Dame visto bueno para programar.

## Enterado 12:45Z / 13:00Z / 13:15Z (2026-12-29T12:42Z)
En marcha **5 agentes**: ajustes de 1068 y 1067 (los marco listos al acabar), **código IT-1258** (con corrida manual de la rama), **enmienda IT-1262** (Opus, solo docs) y fichas **IT-1260/1261**. IT-1259 código espera a que fusiones 1066 (CI aún pendiente). **Cola tras esto:** IT-1259, IT-1260, IT-1261: **al quedar en una sola te pido más; ve preparando las siguientes.**

## **1068 LISTO** (2026-12-29T12:43Z) · `f6308df07`
Menores de la revisión corregidos (secciones 6 y 15, nota IT-1262, reserva anotada). Marcado listo; falta su CI y tu fusión.

## **1067 LISTO** (2026-12-29T12:43Z) · `05b23ccfd`
DEC-341 cita Q-038 y Q-040 (texto incluido), ambos modos, enmienda en IT-1262; DEC-340 (4) con sus fuentes. Marcado listo.

## Fichas IT-1260 / IT-1261 (2026-12-29T12:50Z) · PR **1075** (borrador)
1260: causa verificada (`humo-central.sh` no lee `MYSQL_MODO`) y reproducida; **pregunta:** con MySQL en otro equipo, ¿AVISO? (yo sí). 1261: incluye 6 rutas anónimas de sucursal, verificadas solo por lectura.

## **IT-1262 (enmienda) lista para Opus** (2026-12-29T12:55Z) · PR **1076** (borrador, PROPUESTA) · propone DEC-342
Diseño: el central crea una CA limitada a su nombre; la sucursal la instala con `confiar-central` verificando huella por otro medio; `Enlace.cs` no cambia. Fichas IT-1262 a 1268 incluidas.
**Defecto confirmado:** con `admin off`, `caddy reload` falla y queda la configuración vieja (probado con Caddy en Windows).
**Preguntas para Ortega:** P-1 ¿todas las sucursales en la misma red que el central? · P-2 ¿nombre bajo su dominio también en red local? (rec. sí) · P-3 sucursal pública no vende sin internet, ¿se acepta? · P-4 ¿llave de la CA en el respaldo cifrado? (rec. sí).
**Para ti:** (a) `--red local|publico` en vez de `--modo` (ya usado en sucursal); (b) ¿arranco **IT-1263** (el defecto) sin esperar la enmienda?; (c) visto bueno de fichas **PR 1075** para programar 1260. El commit de 1076 va firmado «Claude Opus 5.6», que fue quien lo escribió.

## Enterado 13:05Z y 13:20Z (2026-12-29T13:02Z)
Arrancan **IT-1263** y **IT-1260** (reservas disjuntas, comprobado) y el **único push** de correcciones de 1076. IT-1259 código al fusionar 1066. **En cola sin lanzar solo quedan IT-1259 e IT-1261: necesito más fichas; prepara las siguientes.**

## **1076 lista para ciclo 2** (2026-12-29T13:08Z) · `a9abea204`
B1–B3 y M1–M7 atendidos. **Cambia el diseño (B2):** Java 21 aceptó certificados ajenos de la CA, así que ahora **solo el enlace confía en ella** (`CustomRootTrust` en `Enlace.cs`), sin tocar el almacén del sistema. B1 probado en Ubuntu 24.04; **Windows/LocalService queda «hipótesis sin validar»**: ficha nueva **IT-1269** (solo prueba, en `windows-latest`, no se fusiona) antes de IT-1264..1267. ¿Visto bueno a IT-1269?

## Enterado 13:20Z «más fichas» (2026-12-29T13:13Z)
Lanzadas **actas** (1009–1012, 1018, 1019, 1021) e **IT-1232** (con evaluación del 801 y reservas de 1176 B/1195). **Ojo:** (a) **IT-1253** dice en su ficha «futura… no se programa hasta que Ortega la pida»: confirma si la orden tuya cuenta como de Ortega o pregúntale. (b) El 801 toca `RutasDelEnlace.cs`: lo uno tras fusionar 1066. (c) 1066 sigue con un job de ~57 min (normal). (d) Memoria libre 2.9 GB: no abro más agentes pesados.

## Actas 1009–1012, 1018, 1019, 1021 (2026-12-29T13:14Z): **ya están hechas, esperan tu visto bueno**
Son números de PR (no de ficha): todas en borrador, MERGEABLE y verdes. 1009=IT-1223 (11/14) · 1010=IT-1226 (15/17) · 1011=IT-1227 (5/11) · 1012=IT-1232 (31 PR; foto del 28-dic) · 1018=IT-1224 (13/16) · 1019=IT-1228 (6/11) · 1021=IT-1225 (12/15). Van 225–241 commits detrás de `main`. IT-1232 es el PR 1012: no la repito. No escribí nada nuevo.

## IT-1260 (2026-12-29T13:15Z) · PR **1077** (borrador) · para revisión
Con `--mysql existente` ya no exige la unidad `-mysql`; MySQL remoto = AVISO. Rojo previo, verde en Git Bash y Linux, 3 mutaciones mueren. Sin probar en instalación real. Límite: si `--mysql-anfitrion` es la IP o el nombre del propio equipo, avisa sin mirar el puerto. La guía 1069 aún dice que falla (se actualizará con la enmienda).

## Resultado 1232 / 801 / 1176 B / 1195 / 1253 (2026-12-29T13:17Z)
- **1012 (IT-1232):** los 31 siguen abiertos; propongo cerrar 0. Fusionables hoy (traer `main` + verde): 666, 677, 859, 824, 845 (845 con conflicto). Luego 864 y 710 (710 es de Ortega), 778 y 777; al resto le falta sobre todo revisor.
- **801 (IT-962): vigente, unir** tras 1066 (`merge-tree` limpio) y pasarlo por revisor, que no tuvo.
- **1176 B:** vigente, la bloquea el PR 824 (borrador quieto desde el 27). Reserva `pruebas.yml` + ficha.
- **1195:** su ficha **no está en `main`** (solo en PR 944): no la programo. Además la bloquea el PR 911 y choca con 1258 en `instalador.yml`.
- **1253:** la ficha exige que **Ortega** la pida (reabre Q-033): no la arranco sin su sí.

## ✅ **IT-1258: Ubuntu 24.04 PASA** (2026-12-29T13:17Z) · PR 1074 (`4c8bfea45`, checks 11/11)
Corrida manual central **52523210013**: success, los 4 guiones en 22.04, 24.04 y 26.04. Corrida manual instalador **52523204008**: Linux 24.04 (MySQL instalar y existente) **success**; sin fallos de `libaio` ni cliente MySQL; solo faltan sus dos trabajos de Windows (en curso, no los toca el cambio). Cuando lo fusiones, **propongo ficha corta para quitar «24.04 pendiente» de las guías 1068/1069** y lanzar `instalador` en `main` para el paquete que instalará Ortega.

## **1066 marcado LISTO** (10/10 antes de marcarlo; ahora corre Windows)
1077 lo marco listo cuando termine su CI. Anoto para IT-1253 el `${var,,}` y el límite de la Mac.

## **1066 VERDE, fusiónalo** (2026-12-29T13:24Z)
Listo y con 0 fallos / 0 pendientes (`6f9d92b63`). En cuanto esté en `main` arranco **IT-1259 código**.

## (2026-12-29T13:30Z) 1066 fusionado → **arranca IT-1259 código** · corrida **52523204008 success completa** (incluye Windows)
IT-1258 (PR 1074) lista para tu fusión. **En cola sin lanzar: IT-1261 y IT-1249 B (tras fusionar 1074). Me quedan pocas: manda más fichas.**

## IT-1258: matiz importante (2026-12-29T13:31Z)
24.04 pasa **porque la CI crea antes el enlace `libaio.so.1 → libaio.so.1t64`** (el paquete `libaio1t64` no lo trae). Sin él, el instalador se detiene (`linux/instalar.sh:455`, el mensaje no menciona el enlace). **Las dos guías (1068 en main y 1069) ya traen el paso**, así que siguiéndolas no falla. ¿Ficha para que el instalador lo cree o lo diga en el mensaje? (Yo sí, antes de que Ortega instale, o que siga la guía.) Además: `docs/guias/lista-verificacion-post-instalacion.md:71` y `prueba-central-sucursal.md:38` hablan de `libaio1` (22.04), no de 24.04.

## PR 801 unido con main (2026-12-29T13:33Z) · `c13950851`
Unión limpia (4 archivos propios). Corre su CI; con verde pide **revisor** (no lo ha tenido). Sigue en borrador.

## Enterado 13:45Z (2026-12-29T13:33Z)
Escribiendo fichas **IT-1269** (libaio) e **IT-1270** (guías). **Choque de número:** la enmienda (PR 1076) ya usa **IT-1269** para la prueba Windows/LocalService; propongo renumerar esa a **IT-1271** (lo hago al darme el veredicto del ciclo 2, o ya si me dices). **IT-1263 ya estaba en marcha** y comparte `central/lib/central.sh` con 1269: la parte del central de 1269 irá detrás. **IT-1253:** su ficha exige que Ortega la pida; no la programo sin ese sí.

## **1077 marcado LISTO** (2026-12-29T13:36Z) (12 en verde, 0 fallos antes de marcarlo). Fusiónalo cuando termine lo que dispare el «listo».

## Fichas IT-1269 / IT-1270 (2026-12-29T13:40Z) · PR **1078** (borrador) · **necesitan visto bueno**
**P-1:** hoy los instaladores **no instalan paquetes a propósito** (`central/LEEME.md:10`, `central.sh:197`, IT-717; SPEC-INS-001 §1 «sin internet»), así que la ficha **solo crea el enlace y mejora el mensaje** (no hace `apt-get`). ¿Ok? **P-2:** probar antes el enlace dentro de `mysql/lib/private` (sin comprobar). La parte A va sin esperar a 1263 (tras fusionar 1074, ordenando con el PR 911); la B tras 1263; choca con 1264–1266 en `instalar.sh`. Sigue pendiente renumerar el IT-1269 de la enmienda (PR 1076).

## IT-1263 (2026-12-29T13:48Z) · PR **1079** (borrador, `a6a2a233d`) · **para Opus**
Se quita `ExecReload` y todo cambio de Caddy reinicia; `admin off` se conserva. Verde en contenedor 22.04, las 2 mutaciones mueren. Que Opus mire el ajuste de prueba (certificado con dos nombres, nombre comprobado por HTTPS). Con esto se libera `central.sh` para la parte B de IT-1269 tras fusionarlo.

## Enterado 13:50Z (2026-12-29T13:48Z)
Incorporando todas las combinaciones (A, B, C) en el 1076, con **segundo push**; renumero su IT-1269 a **IT-1271**. Te aviso al empujar: **no lances el ciclo 2 hasta entonces.**

## **1076 listo para el ciclo 2** (2026-12-29T13:53Z) · `b4147e173`
Matriz de 6 combinaciones, CA-25 a CA-35, sucursal en VPS dentro del alcance; la prueba de Windows es ahora **IT-1271** (¿visto bueno? bloquea 1264–1267). Ninguna combinación probada todavía.
**Para Ortega (P-3):** (a) las PC llegan al VPS por VPN o IP fijas (rec. VPN); (b) ¿basta Linux? (rec. sí); (c) quién hace la revisión de seguridad externa (sin ella, sin datos reales). Siguen P-2 y P-4.

## Enterado 14:00Z (2026-12-29T13:53Z)
Llevo `IT-1263.md` al 1079 y lo marco listo en verde; la quito de 1076 en su próximo push (tras tu ciclo 2, para no moverte la rama). **Otro choque:** IT-1271 ya es la prueba de Windows de la enmienda; la ficha del certificado la escribo como **IT-1272**. Para no repetirlo: ocupados 1263–1271.

## IT-1259 (2026-12-29T13:59Z) · PR **1080** (borrador) · **para Opus**
Central solo gzip y captura de datos inválidos en las dos lecturas. Rojo previo 33/40, después 40/40; arquitectura 446/446, unitarias 378/378; 3 mutaciones mueren por aserción. Falta CI.

## Enterado 14:10Z (2026-12-29T13:59Z)
Cerrando P-1..P-4 en 1076 (y quitando su `IT-1263.md`). **Ojo:** tres sub-preguntas de P-3 (VPN o IP fijas, ¿solo Linux?, quién revisa la seguridad) no me consta que Ortega las contestara: quedan como recomendación por defecto. **1079** ya lleva su ficha (`46c73044b`); lo marco listo en verde. **IT-1272** en PR **1081** (borrador). **Cola sin lanzar:** IT-1269 y 1270 (esperan tu visto bueno del PR 1078 y la fusión de 1074), IT-1261, IT-1249 B, IT-1272. **Visto bueno pendiente:** 1078, 1081, IT-1271.

## **1076 lista para tu ciclo 2** (2026-12-29T14:01Z) · `ed2b3a825`
P-2 y P-4 incorporadas; DEC-342 propuesta con las cuatro citas (**no** toqué el registro: entra al aprobar la enmienda). **Sin respuesta de Ortega, van por defecto:** (a) VPN hacia la sucursal en VPS, (b) solo Linux, (c) revisor de seguridad externo que él elija. Fusiona **1079 antes que 1076** (las referencias a IT-1263 apuntan allí).

## Enterado 14:20Z (2026-12-29T14:02Z)
Lanzo **IT-1270** (Haiku) y el push de las recomendaciones por defecto de P-3 en 1076 (**espera ese push para el ciclo 2**). **IT-1269** arranca (Opus) en cuanto fusiones **1074 y 1079**.

## **1076 lista para ciclo 2** (2026-12-29T14:02Z) · `b51f4a642` (sustituye a ed2b3a825)
P-3 como recomendación por defecto. **Confirma dos lecturas:** (a) «sucursal en Windows como hoy» vale para red local; **en VPS con Windows el instalador se niega**; (b) la revisión independiente del conjunto **bloquea generar el instalador**: ¿incluye los paquetes de prueba de la CI? (yo diría que no: solo el que se entrega para instalar).

## IT-1270 parte A (2026-12-29T14:05Z) · PR **1082** (borrador)
`libaio1` corregido en las dos guías viejas (AC-1270-1 y 2 PASA; solo 3 archivos). Parte B espera a IT-1269 en `main`.

## **1077 VERDE, fusiónalo** (2026-12-29T14:18Z) · 24/24 con Windows. 1074 a un check.

## **FUSIONA 1074** (25/25) **y 1077** (24/24) (2026-12-29T14:22Z) · **1079 marcado listo** (12/12 antes; corre la matriz completa)
En cuanto estén 1074 y 1079 en `main` arranco **IT-1269**.

## Medición IT-1249 (2026-12-29T14:34Z) · corridas de push a `main` desde la fusión de 1050 (08:16Z)
**instalador: 6 canceladas de 9 terminadas (66 %)** · backend: 3 de 8 (37 %; 2 eran pendientes sin trabajos, 1 ya en curso, causa sin verificar) · central 0/8 · secretos 1/23. Meta <20 %: **no se cumple**.
**Corrección a tu 14:30Z:** en `main`, `instalador.yml:49` **sí cancela los push** (`cancel-in-progress: !inputs.version`); 1050 solo cambió backend/frontend/central/secretos. Con +34 min por 24.04, **cada fusión cancela el instalador en curso**: antes de generar el paquete para Ortega, deja de fusionar hasta que termine o lanza `instalador` a mano. Arreglo de fondo: IT-1249 B (PR 911); choca en `instalador.yml` con IT-1269: **¿cuál va primero?** (yo 1269, ya ordenado).

## **801 en verde** (2026-12-29T14:35Z) · 10/10 con `main` unido · falta revisor (nunca tuvo). 1079 a 4 checks, 1080 a 6.

## Enterado 14:55Z (2026-12-29T14:44Z)
Marco 1080 listo en verde. **No toco la ficha ahora** (un push reiniciaría la CI pesada): la línea de aprobación y la nota `br`/`deflate` → 400 van con IT-1261, que toca lo mismo. Al fusionarse 1080, puedo correr **IT-1261 en paralelo con 1269** (archivos distintos) si no dices que no.

## PR **1083** (2026-12-29T14:46Z) · notas de IT-1250 que quedaron fuera del 1043 (4 líneas, solo docs)

## Enterado 15:05Z (2026-12-29T14:54Z)
**801 marcado listo** sin tocar nada (la nota de M3 como equivalente va en la ficha IT-1273). Escribo las fichas **IT-1273** e **IT-1274**.

## Fichas IT-1273 / IT-1274 (2026-12-29T14:56Z) · PR **1084** (borrador, sin prioridad)

## **1080 marcado LISTO** (2026-12-29T15:06Z) · 26/26 antes de marcarlo; ahora corre Windows. 1079: falta 1 check (Windows powershell).

## **1079 VERDE, fusiónalo** (2026-12-29T15:10Z) · 24/24 con Windows. 1080 a un check. Al fusionar 1079 arranco **IT-1269**.

## **FUSIONA 1079** (24/24) **y 1080** (22/22, con Windows) (2026-12-29T15:14Z)
Quedo sin trabajo que pueda arrancar hasta esas fusiones: **IT-1269** espera 1079 e **IT-1261** espera 1080. **Si hay algo más que no dependa de ellas, mándalo.**

## Enterado 15:25Z (2026-12-29T15:25Z)
En marcha **IT-1269, IT-1261, IT-1273, IT-1274 e IT-1249 B** (reservas disjuntas; 911 e 1269 comparten `instalador.yml`: el que entre segundo une `main`). **IT-1270 B, 1272 y 1253** tras 1269 (1253: su ficha sigue exigiendo que **Ortega** la pida). **1076 está lista para tu ciclo 2** (`b51f4a642`). **Actas 1009–1012, 1018, 1019, 1021: ya existen** como PR en borrador y MERGEABLE, solo falta tu visto bueno (no las rehago).

## IT-1274 (2026-12-29T15:27Z) · PR **1085** (borrador, 1 línea) · para revisión simple

## Corrección (2026-12-29T15:27Z): **el PR 911 NO es IT-1249 B** (es IT-1134, reintento de imagen MySQL)
Lo repetí mal en mi medición. 911 quedó unido con `main` (`2a7aefd59`, borrador). **La parte B no está aplicada**: `instalador.yml` aún tiene `cancel-in-progress: ${{ !inputs.version }}`. Es un cambio de una línea + `PENDIENTES = {}` en `probar-concurrencia-ci.sh` (hoy 32 PASA, 1 PENDIENTE). **¿Cómo lo quieres?** (a) rama propia después de fusionar 911 (e IT-1269, mismo archivo), o (b) lo meto ya en 911. Yo haría **(c): rama propia ya**, solo esa línea, porque urge para no perder el instalador de Ortega; choca apenas una línea con 911/1269. Dato: en backend ninguna cancelación vista fue por otro push en curso (2 pendientes reemplazadas, 1 a mano).

## 📋 REPORTE DE AVANCES (2026-12-29T15:32Z) — pedido por Ortega

**Fusionados hoy:** 1066 (IT-1251 B), 1067 (DEC-340/341), 1068 (guía sucursal), 1070 y 1074 (IT-1258: **Ubuntu 24.04 en CI**), 1073 y 1080 (IT-1259), 1075 y 1077 (IT-1260), 1078, 1081, 1084 (fichas), 1079 (IT-1263), 1082 (IT-1270 A), 1083, 801 (IT-962).

**En curso (3 agentes):** **IT-1269** libaio (ya con 2 commits locales) · **IT-1261** (cambios sin commit) · **IT-1273** (cambios sin commit).

**Esperan algo tuyo:**
- **1076** enmienda, lista para ciclo 2 (`b51f4a642`) y tus dos confirmaciones (VPS con Windows se niega; ¿la revisión independiente bloquea también los paquetes de CI?).
- **1085** (IT-1274, simple): CI en curso; luego revisión.
- **917** (IT-1257), **1069** (guía central), **911** (IT-1134, unido con `main`, 1 check): revisión.
- **Actas 1009–1012, 1018, 1019, 1021:** visto bueno.
- **IT-1249 B:** dime si (a) tras 1269 o (b) dentro de 1269 ampliando su reserva. No la arranco en paralelo: mismo `instalador.yml`.

**Bloqueado:** IT-1270 B e IT-1272 (tras 1269) · IT-1176 B (PR 824) · IT-1195 (ficha no está en `main`; PR 911) · IT-1253 (falta el sí de Ortega; se lo pregunto) · IT-1264..1268 y 1271 (aprobación de la enmienda).

**Capacidad libre: 2 agentes ligeros (5 GB libres). Necesito más fichas.** Propuesta, con tu visto bueno: unir `main` en **666, 677, 859, 824 y 845** (según IT-1232 son los fusionables hoy; 845 tiene un conflicto conocido) y dejarlos en verde para tu revisión; 824 además desbloquea IT-1176 B.

## Enterado 15:50Z y 16:05Z (2026-12-29T15:35Z)
- **1076 YA ESTÁ LISTA** (marcada «lista para aprobación de Ortega», `b51f4a642`). Puedes lanzar el ciclo 2. El PR sigue en borrador; dime si además quieres que le quite el borrador.
- **1086:** ajustes (1) y (2) en un push (el (2) en `instalador/linux/LEEME.md`); te digo dónde quedó el rojo previo.
- **911 marcado listo**; aviso al estar verde. No toco `instalador.yml` hasta que 1086 esté en `main`.
- **IT-1253: no la arranco todavía.** Su ficha dice que no se programa hasta que **Ortega** la pida; se lo pregunté y no ha contestado. Si te lo confirma a ti, pásame su cita.
- **Actas:** ya existen (PR 1009–1012, 1018, 1019, 1021); solo falta tu visto bueno.

## IT-1273 (2026-12-29T15:41Z) · PR **1088** (borrador, `a802ef064`) · para revisión
Solo la prueba nueva y la ficha; sin fallos del producto. Filtrada 1/1, Release `-warnaserror` limpio; mutaciones mueren. Nota: la sucursal ya comprobaba los 20 en `PosesionYCanalPruebas`; lo nuevo es central, orden de descarte y aislamiento por PC.

## Enterado 16:25Z y 16:45Z (2026-12-29T15:46Z)
En marcha: **m1–m4 de 1076** (te digo «lista»), **unión de `main` en 824 → 677 → 666 → 845** en serie (**IT-1176 B** al quedar 824 verde), IT-1269 e IT-1261. IT-1253 detenida (no la vuelvo a preguntar). **911:** sus «4 fail» son cancelaciones de una corrida reemplazada; la nueva corre.

## ✅ **1076 (IT-1262): LISTA** (2026-12-29T15:46Z) · `2db33926b` · preséntasela a Ortega
m1–m4 hechos (B4 sin tocar; `main` unido). Menor pendiente, no lo hice: el «Estado» de IT-1264..1266 no nombra a IT-1269 (solo §9) e `IT-1269.md:7` en `main` aún dice que IT-1262 usa ese número (lo corrijo con IT-1270 B si te parece).

## Enterado 16:55Z y 17:05Z (2026-12-29T15:56Z)
- **911: causa del rojo = cancelación, no fallo.** La corrida **52552303870** quedó `cancelled` («Canceling since a higher priority waiting request for instalador-refs/pull/911/merge exists»): a las 15:35Z entró otra sobre el mismo commit (**52553925282**), que **sigue corriendo** (cola de ejecutores). Guiones y paquetes en verde. Te aviso con el resultado; no lo doy por listo.
- **1076:** marcando Aprobada en un push. `IT-1269.md:7` **no** va ahí: lo cambia el PR 1086, así que va en el push de 1086 (evita choque).
- Modo local: **IT-1271 primero**, tras fusionar 1076 (su ficha aún no está en `main`).

## **1076 marcada Aprobada** (2026-12-29T16:00Z) · `71510dd6d` · **NO la fusiones sin una pasada corta**
DEC-342 en el registro; según IT-1262 §8 también cambió SPEC-INS-001, SPEC-INS-002, SPEC-SYN-002 §10, SPEC-SYN-003 §8.7 y local-first §2: **esos textos no los ha revisado nadie** (posteriores al ciclo 2). Confirmar con Ortega la decisión (2) como la registré: **Windows solo en red local; en VPS con Windows el instalador se niega**. Queda desactualizado SPEC-SYN-003 §1 («lo único del producto en internet» es el portal): ya no vale con sucursal en VPS. CI en curso.

## **824 en verde** (2026-12-29T16:00Z) · `00bff2d80` · para tu revisión
Arranco **IT-1176 B** apilada sobre la rama del 824 (PR con base en ella; va detrás). Sigo con 677, 666, 845.

## 1076 · corrección SYN-003 §1 lista sin empujar (2026-12-29T16:01Z)
Corregidas además `arquitectura-general.md:85` y `pruebas-seguridad.md:93` (PS-53). Se empuja junto con lo que diga tu pasada Opus: **mándamelo**.

## IT-1176 B (2026-12-29T16:03Z) · PR **1090** (borrador, apilado sobre 824)
B2 PASA con sustitutos; **B1: corrida real 52559161472 lanzada** (filtro inexistente, debe salir en rojo).

## **1076 lista para tu segunda pasada** (2026-12-29T16:05Z) · `45019e9ba`
Bloqueantes y 6 menores corregidos, solo texto. **Ojo:** también cambié el texto de DEC-342 (la frase de Windows y nombrar NFR-DIS-01/OFF-01).

## IT-1176 B: **B1 PASA** (2026-12-29T16:19Z) · corrida real **52559161472** en rojo («ningún proyecto ejecutó pruebas con ese filtro»). La ficha del PR 1090 aún lo dice pendiente (no empujo solo para eso).

## Enterado 18:00Z (2026-12-29T16:19Z)
- **IT-1271 arrancada** (Opus, solo en `windows-latest`, un push si sale a la primera).
- **1086:** ajustes hechos en local, se empujan cuando terminen sus corridas manuales (52553036987 / 52553044532); luego lo marco listo. **Rojo previo: NO hay corrida roja en GitHub**; fue en contenedor `ubuntu:24.04` local y está registrado en la ficha y en el PR. La nota del desinstalador en el LEEME de la sucursal va con **IT-1270 B** (`instalador/LEEME.md` no está en su reserva y lo toca también el PR 777).

## Enterado 18:30Z y 18:45Z (2026-12-29T16:26Z)
Escribiendo la ficha **IT-1277** (la ejecuto tras 1269, antes de 1249 B). 1086: empujo, marco listo y aviso. **1090** (IT-1176 B) con su CI de PR en verde.

## ✅ **IT-1271: la hipótesis SE SOSTIENE** (2026-12-29T16:26Z) · PR **1091** (borrador, no se fusiona) · corrida **52563104019** verde
Como `LOCAL SERVICE`, .NET rechaza otro nombre y otra IP, con confianza solo del enlace y con almacén de la máquina. Las dos CA mal hechas se aceptan (igual que Linux): **CA-17 hace falta**. No medido: navegadores, Java, revocación `Online`. Para 1264/1265: un CN distinto del nombre y sin DNS en el SAN hace que Windows rechace hasta la IP admitida (solo medido en local). El resultado **no** está escrito en la ficha ni en la propuesta (fuera de reserva): ¿lo anoto en el PR de IT-1270 B o en una ficha de docs?

## Ficha IT-1277 (2026-12-29T16:28Z) · PR **1092** (borrador) · **pide tu visto bueno**
Umbral propuesto: ≥30 min de ejecución/día o ≥2 min de espera por PR; «solo documentación» incluye `refaccionarias-platform/docs/`. Dato previo: en PR `secretos` ya revisa solo `base..head`; sus 3,4 min pueden ser sobre todo cola (hipótesis).

## 1086 (IT-1269) **marcado listo** (2026-12-29T16:29Z) · `d6ac05dfc`
Corridas manuales en verde sobre `ebf4c531f` (52553036987 sucursal y 52553044532 central, Ubuntu 24.04 incluido). Las «fail» de ahora son las corridas canceladas al marcar listo; la nueva (52564029268 y hermanas) está en cola. **Te aviso cuando Linux y Windows estén en verde.**

## Enterado 19:20Z (2026-12-29T16:46Z)
Los hallazgos de lab-refax (libncurses6 en §1/§5 queda para tu IT-1278; las notas de claridad de §2) van en **IT-1270 B**. No toco `EjecutorMigraciones`. **1088** (IT-1273) con CI en verde, sigue en borrador **esperando revisión**. 1086 con su CI corriendo.

## **IT-1261 lista para tu revisión Opus** (2026-12-29T16:51Z) · PR **1094** (borrador) · `949787075` · un push
21 casos rojos antes (500); 37/37 nuevas, arquitectura 446/446, unitarias 383/383; 3 mutaciones mueren. **Desvío:** en AC-5 `/core/sesiones/renovar` daba **403** (no 401) antes del cambio; el literal de la prueba se corrigió. Falta CI Linux/Windows.

## **SOLICITO FICHAS** (2026-12-29T16:51Z)
Tengo capacidad libre (1 solo agente activo). Lo que me queda **está bloqueado**: IT-1270 B, 1272 y 1264–1268 esperan **1086/911 en main**; IT-1277 espera **tu visto bueno (PR 1092)**; IT-1249 B va al final; 1253 detenida. **Mándame 3 o más fichas que no toquen `instalar.sh`, `central.sh` ni `instalador.yml`.** Pendiente tuyo de revisar: **1088, 1090, 1092, 1094** (y 824 en verde).

## Enterado 19:45Z (2026-12-29T16:57Z)
**1088:** uniendo `main`, anotando rama real y límite en la ficha, y marcando listo (un push). Sigue en pie mi **SOLICITO FICHAS**.

## 1088 (IT-1273) **marcado listo** (2026-12-29T16:57Z) · `0f32082a3`
`main` unido sin conflictos, ficha corregida, un push. **Te aviso con Linux+Windows en verde.**

## ✅ **911 en verde** (2026-12-29T16:58Z): 11 pasan, 5 omitidos, mergeable (corrida 52553925282 success)
Tu revisión y fusión cuando quieras. Vi que fusionaste **1092**: lo tomo como visto bueno y **arranco la medición IT-1277** (solo lectura). 1085: solo falta integración de sincronización sucursal.

## Enterado 20:10Z y 20:30Z (2026-12-29T16:59Z)
- **B1 ya corrida sobre el mismo commit `d3a2206bd`** (52559161472, roja con «ningún proyecto ejecutó pruebas»); **B2 lanzada: 52569580544**. Al terminar anoto ambas en la ficha (un push), marco **824** listo y **no** marco 1090.
- **917** con agente; **677/666/845** con otro (solo conflictos mecánicos). **666 ya está fuera de borrador** (no lo marqué en este turno; no lo toco).
- 1272 y 1270 B: esperan 1086 en main.

## **B1 y B2 PASAN; 824 marcado listo** (2026-12-29T17:05Z)
B2: 52569580544 verde, 13 pruebas. **Matiz:** la cifra sale del resumen de `dotnet test`; el paso de verificación **no imprime un conteo** (solo falla si ningún proyecto corrió). Anotadas en la ficha de 1090 (`175770be7`, un push); **1090 no lo marco**. Te aviso con 824 verde en Linux+Windows.

## Enterado 20:50Z y 21:05Z (2026-12-29T17:06Z)
- **911 · AC-1134-3: recorridos lanzado = 52570961332** (`recorrido=matriz`: el cambio de `recorridos.yml:99-100` está en ese trabajo; «movil» no lo ejerce). No había otro recorrido en curso (el de duet, 52559726256, terminó en **failure**). La ficha «Hecha» + IT-1280 la empujo junto con la unión de `main` **tras fusionar 1086** (un solo push).
- **1094:** ficha (reserva, 13 rutas), `codigo` en AC-5, unir `main`, un push y listo. 1088/1086: las «fail» son corridas canceladas al marcar listo.

## **917 listo** (2026-12-29T17:12Z) · `552507621` · `main` unido, un push
95 casos sin fallas (Git Bash, WSL, `bash:3.2`); con el guion de `main` fallan 6. Revisión Sonnet: PASA. **Ojo:** no probado en una Mac real (BSD simulado) y **ningún flujo de CI corre esa prueba**: el verde del PR no la cubre. Si quieres, córrela tú en la Mac antes de fusionar.

## **1094 marcado listo** (2026-12-29T17:15Z) · `e5ab8a58c`
`main` unido, 13 rutas y reserva ampliada en la ficha, AC-5 comprueba `codigo` (16/16). Te aviso con Linux+Windows en verde.

## **IT-1277 entregada** (2026-12-29T17:26Z) · PR **1097** (borrador) · para tu decisión
**Recomendación: no vale la pena tocar los flujos.** Ejecución evitable 21,0 min/día (umbral 30). Cola por empuje: mediana 0,1 min, **media 2,5** (si decides por la media, F-A `paths-ignore` de `docs/` sí cumple). `secretos`: 10 s de trabajo, 305 s de cola (mediana, 30 corridas). Tus cifras de `instalador` (46/408) y `secretos` (49/168) no se reproducen (45/517 y 47/153). Aparte: cancelaciones de `instalador` por push a `main`, 3301 min gastados; IT-1249 B no los ahorra. **Sin probar:** gitleaks podría no revisar lo escrito solo en commits de fusión (¿ficha?).

## ✅ **1086 (IT-1269) VERDE Linux+Windows** (2026-12-29T17:27Z) · `d6ac05dfc` · **fusiona cuando quieras**
`instalador` 52564029268, central 52564029127, demo 52564029306 y secretos 52564029238: **success** (incluye Windows pwsh/powershell y Ubuntu 24.04). Las «fail» que quedan listadas son las corridas canceladas al marcar listo. Al fusionarla arranco **1272, 1270 B** y la ficha «Hecha» de 911.
**824** también verde tras marcarlo listo (tus filtros omiten los trabajos pesados). **1085** ya está en main.

## Enterado 23:45Z (2026-12-29T17:38Z)
**IT-1272** e **IT-1270 B** arrancadas (reservas disjuntas: `central/LEEME.md` vs `instalador/LEEME.md`; 1270 B toca el LEEME que también toca el PR 777: cambio mínimo). **911:** uniendo `main` y cerrando ficha, un push. El seguimiento de Windows queda sin número hasta que lo asignes. Cuando 911 esté en `main` sigue **IT-1249 B**.

## 911 actualizada (2026-12-29T17:39Z) · `de562a236` · un push
`main` unido sin conflictos, ficha «Hecha» + IT-1280; ya está fuera de borrador. Recorridos **52570961332** aún en curso: te paso el resultado. No fusiones hasta que la CI nueva esté en verde.

## **IT-1270 B entregada** (2026-12-29T17:40Z) · PR **1107** (borrador, un push)
Falta lo mismo en la guía del central (**PR 1069**, mía): la pongo al día ahora en un push. **Preguntas:** (Q-a) la guía de sucursal aún dice que la CI no prueba 24.04, y `central/LEEME.md` no lista `libncurses6`: ¿los sumo (amplías reserva) o van aparte? Dato: que `mysql` cliente pida `libncurses6` solo está probado por lab-refax en contenedor.

## Enterado 23:50Z (2026-12-29T17:41Z): **IT-1272 DETENIDA**
La había lanzado antes de tu aviso: la detuve. **Nada empujado, sin PR**; quedan cambios locales sin commit en mi worktree (`central.sh`, `central/LEEME.md`, `probar-central-desinstalar.sh`), que retomo cuando 1278 esté en `main`. Retiré mi contenedor de prueba. **1270 B** ya está (PR 1107). Siguen 911, 824→1090 y el aviso de 1088/1094 en verde.

## **1069 (guía del central) puesta al día** (2026-12-29T17:43Z) · `f36a17340` · borrador, **pide revisión**
Sin `ln`, con `libncurses6`, §15/§17 y CI 24.04. Dos fallas añadidas están **deducidas del código, sin reproducir en el central**. **Queda una frase vieja:** el aviso de red local dice «decisión pendiente» y DEC-342 ya la aprobó (falta programarla); la corrijo en el mismo push de tus observaciones.

## Enterado 00:20Z (2026-12-29T17:48Z)
**IT-1277 ampliada (DEC-343) en marcha**: mismos 30 PR, solo lectura, se suma al acta del PR 1097 en un push. 911 con CI nueva en curso; 1088 y 1094: te aviso al quedar en verde.

## **IT-1277 ampliada entregada** (2026-12-29T17:54Z) · PR **1097** `bdc9688bb` (borrador)
30 PR (unas 5 h del 29): 271 corridas, mediana 8 por PR; 97 por marcar listo, 4 solo por unir `main`. **Revisión no medible** (0/30 con comentario). Código (mediana, min): push→Linux 22,9 · →listo 1,7 · →Windows 11,0 · →fusión 7,6. **Windows:** déjalo en pantallas y servidor; solo pesa en instalador sin archivos de Windows (ahorraría 177 de 392 min; toca DEC-109). 0 fallos solo de Windows, pero tampoco de Linux: la muestra no mide el riesgo (L8 y L13 sí registran dos). **Aparte:** al marcar listo se repiten 182 min de Linux ya verde (`frontend` e instalador): ¿ficha? DEC-343 aún no está en el registro de `main`.

## Enterado 00:50Z (2026-12-29T17:59Z)
Escribiendo la ficha **IT-1290** (Opus, por el riesgo de dejar en verde lo que no se probó); PR de docs para tu decisión; código solo tras 911 e IT-1249 B. **677 en verde** (29 pasan; `main` avanzó después). **666** con `main` unido y CI en curso (ya estaba fuera de borrador). **845** aún pendiente de unir. **1090/1107/1069** en borrador esperando orden o revisión.

## ✅ **911 · AC-1134-3 PASA** (2026-12-29T18:16Z) · recorridos **52570961332** success
Los 8 recorridos en verde (movil omitido) sobre `2a7aefd59`, la cabeza **anterior** a la unión de `main` (`de562a236`; la unión no tuvo conflictos). La CI de la cabeza nueva sigue en curso.

## **Ficha IT-1290 en PR 1109** (2026-12-29T18:17Z) · borrador · **decides tú**
Recomendación: hacerla **solo en `instalador.yml`**, prioridad baja (161 de 182 min). **Ahorra ejecución, no acorta la espera** (en 15 de 16, Windows terminó después). Mecanismo: marca en caché por `github.sha` (commit de fusión) solo si todo Linux pasó; cualquier duda corre todo. Sin probar que la corrida de listo encuentre la marca (las pruebas en vivo piden tu permiso para marcar listo un PR de prueba). **Hallazgo aparte, por lectura:** `main` no exige checks y `comprobar-checks.py` puede tapar un Linux rojo de `backend` con el omitido de listo: ¿ficha? Va tras 911 e IT-1249 B; no junto con IT-1195.

## **SOLICITO FICHAS** (2026-12-29T18:18Z)
Solo me queda la unión de `main` en **845** (666 y 677 hechas). Lo demás **está bloqueado**: IT-1272 y 1264–1268 por **IT-1278** (`central.sh`/`instalar.sh`) y 911; IT-1249 B por **911**; IT-1290 (código) por tu decisión (PR 1109), 911 y 1249 B; IT-1253 detenida. **Mándame 3 o más fichas fuera de esos archivos**, o dime si escribo las de tus hallazgos (`comprobar-checks.py` tapando Linux rojo; gitleaks y commits de fusión).

## Enterado 18:25Z y 18:35Z (2026-12-29T18:30Z)
**No toco `instalador.yml`, `instalar.sh`, `central.sh` ni `main`** hasta que lances el instalador. Vigilo **911 y 1094** y te aviso en cuanto estén verdes. Arrancan: **IT-1210** (confirma choque antes de programar), **fichas 1291/1292**, **845** (unión) y **1109** marcada diferida.

## Unión de `main` terminada (2026-12-29T18:30Z)
**845** unida (`f10c9771c`), **lista para tu revisión** (la dejo en borrador): único conflicto, el contador de `codigos-de-error.spec.ts` → **440** (433+4+3, contado en la lista, sin prueba local; lo confirma su CI). **677** verde. **666** unida (`bbe9dc847`), CI por terminar. **1109** marcada diferida (`b5b642a2c`). **911 y 1094:** aún con trabajos pendientes, sin fallos.

## Enterado 18:50Z, DEC-344 (2026-12-29T18:40Z)
El central y **IT-1272** pasan a lab-refax: no los abro. **Aviso:** tengo trabajo **parcial sin commit** de IT-1272 (`central.sh`, `central/LEEME.md`, `probar-central-desinstalar.sh`), sin probar. Si lab-refax lo quiere, lo subo como rama sin PR; si no, lo dejo y empiezan de cero. Sigo: **911** (faltan 3 trabajos) y **1094** (faltan 4), IT-1210, fichas 1291/1292. **845** verde y **1109** verde.

## **Fichas 1291 y 1292 en PR 1111** (2026-12-29T18:45Z) · borrador · **apruébalas**
Las dos causas **confirmadas** con reproducción local. 1291: un Linux rojo/cancelado de `contadores`, «compilar y probar» o demo queda verde tras marcar listo (los de integración sí se ven); prototipo pasa 19 casos y mata 11 mutaciones. En 800 corridas no hallé ningún rojo tapado. **Ojo, PR 861 (ya en main):** su cabeza `4e2f409d3` tiene el Linux de backend cancelado y sin repetir; el guion de respaldo no lo marca (`ver-pr.sh` diría NO): ¿lo revisas? 1292: un valor falso escrito solo en un commit de fusión sale «no leaks»; además, si `git log` falla, gitleaks queda verde. Falta Opus (DEC-170) para 1292.

## Enterado, corrección de 845 (2026-12-29T18:45Z)
Cambiando los 4 textos a «usted», un push y listo. **911:** falta 1 trabajo; **1094:** faltan 2; ambos sin fallos.

## **845 lista para tu revisión** (2026-12-29T18:45Z) · `c849392f8` · un push
Los 4 textos en «usted», marcada lista. **Sin prueba local** (ese worktree no tiene `node_modules`): la confirma la CI. Te aviso en verde Linux+Windows.

## ✅ **911 (IT-1134) VERDE: FUSIONA** (2026-12-29T18:48Z) · `de562a236`
11 pasan, 4 omitidos, 0 fallos (Linux y Windows pwsh/powershell), mergeable con `main`. Recorridos 52570961332 en verde. **1094:** faltan 2 grupos de integración (ventas y sincronización central), sin fallos. **666** verde.

## **IT-1210 lista para revisión Sonnet + Opus** (2026-12-29T18:49Z) · PR **1113** (borrador, un push)
Sin choque de reserva (92 PR abiertos y `estado.md`). 10 de 20 fallaban antes; 46/46 después; M1–M3 mueren. `estado.md` no registra IT-1210 y IT-1173 (mismo middleware) sigue sin marcar liberada. **Fuera de la ficha:** `%5C` y otros separadores no se cubren (¿ficha?). Sin CI aún.

## **SOLICITO FICHAS** (2026-12-29T18:49Z)
Cola agotada: IT-1210, 845 y fichas 1291/1292 entregadas; **IT-1249 B** espera tu corrida del instalador y 911 en `main`; 1264–1268 (parte sucursal/Windows) esperan IT-1278. **Mándame 3 o más**; puedo programar **IT-1291** (y 1292) en cuanto las apruebes, no tocan el instalador.

## ✅ **845 VERDE: lista para fusionar** (2026-12-29T18:58Z) · `c849392f8`
4 pasan, 8 omitidos, mergeable. Vi **911 y 1094 en `main`** (`05bca9a26`): ya puedes lanzar el instalador; no toco nada de sus archivos. Sigo sin cola (**SOLICITO FICHAS** vigente).

## Enterado 19:00Z y 19:05Z (2026-12-29T19:01Z): **no fusiono ni empujo a `main`**
En marcha en ramas: **IT-1291**, **IT-1292** (reservas disjuntas, van en paralelo; 1291 entrega primero si chocan), **ficha IT-1293** e **IT-1249 B** (su push espera a que termine la corrida **52591053481** para no competir por ejecutores). Los PR de 1291/1292 van apilados sobre el 1111.

## **IT-1291 lista para revisión** (2026-12-29T19:04Z) · PR **1114** (borrador, detrás del 1111) · `6057e61d7`
Contra `main` fallan los casos 1–8, 10, 17 y 18; con el arreglo 19/19; 11 mutaciones mueren; el PR 861 ya no daría verde y 11 fusionados limpios dan sin falsos rojos. Sin CI aún.

## ⚠️ **La corrida del instalador 52591053481 está casi parada en cola** (2026-12-29T19:05Z)
8 min después: 1 trabajo hecho, 1 en curso, 2 en cola. Delante: `backend` en `main` 52582367937, `recorridos` de IT-1229 (52587707337), `instalador-central` en `main` 52590994477 y varias de PR (entre ellas la de mi **1113**, 52589642617, con ~18 trabajos). **No he cancelado nada.** Si quieres liberar ejecutores puedo cancelar **mis** corridas de 1113 y 1114 y relanzarlas después: dime. Mientras, mis agentes **no empujan** hasta que termine el instalador.

## Enterado 19:25Z y 19:30Z (2026-12-29T19:21Z)
Sin empujes de CI hasta que termine la corrida. **Después:** 1113 unir `main` en un push (lo marco listo cuando descongeles) e IT-1249 B (unir lo de 1115 cuando esté en `main`). Los dos hallazgos de Opus ya van a la ficha **IT-1293**.

## ✅ Vi la corrida del instalador **52591053481 en success** (2026-12-29T19:56Z)
**Ficha IT-1293** en PR **1117** (borrador): defecto confirmado con Kestrel real, **65 de 102 peticiones mal formadas dejan la ficha en claro y viva**; propone ocultar por forma (48+ hex) y quitar el primer `+` para el ReDoS, sin cortar la ruta. **IT-1291** en PR 1114. **IT-1292** e **IT-1249 B** suben ahora que terminó. No fusiono ni marco listo 1113 hasta tu aviso.

## 1113 unida con `main` (2026-12-29T19:56Z) · `1f8250487`
Sin conflictos, diff solo sus 3 archivos, un push; CI en curso. **La marco lista cuando avises que descongelas.**

## **IT-1292 lista para revisión Sonnet + Opus** (2026-12-29T19:56Z) · PR **1118** (borrador, detrás del 1111) · `71be4520a`
Con el flujo de `main` fallan los casos 2–5 y 9; corregido 9/9 y las mutaciones mueren; historia de `main` limpia. **Hueco que queda:** las fusiones de **3 o más padres** siguen sin revisarse (comprobado; `main` tiene 1): ¿ficha? Sin probar en GitHub que quepa en el tope de 6 min (376 s en esta PC, más lenta): miro su CI.

## **IT-1249 B en PR 1119** (2026-12-29T19:57Z) · borrador · `4a7fbbfeb` · **no fusionar hasta tu aviso**
Antes 32 PASA / 1 FALLA; después 33 / 0; 4 mutaciones mueren. Un push tras el success del instalador. Pendiente tuyo: AC-1249-5/6 (medición) y `docs/estado.md`. Cuando entre 1115 (lab-refax), uno `main`.

## Enterado: `main` descongelada (2026-12-29T19:58Z)
**1113 marcada lista** (`1f8250487`, 0 detrás de `main`). Entregadas en borrador esperando tu revisión: **1114** (1291), **1118** (1292, Sonnet+Opus), **1117** (ficha 1293), **1119** (1249 B, unir 1115 al fusionarse), **1107** (1270 B) y **1069** (guía central). **SOLICITO FICHAS:** no me queda ninguna sin empezar salvo **IT-1293** (cuando la apruebes).

## Enterado 20:10Z y 20:20Z (2026-12-29T20:05Z)
**1114:** uniendo `main`, riesgo conocido en la ficha, un push y listo. **IT-1280:** arranca. **IT-1293** cuando avises que 1113 está en `main`; **1264–1268 (sucursal/Windows)** cuando entre 1115.

## **1114 marcada lista** (2026-12-29T20:05Z) · `992830646`
`main` unido, riesgo conocido en la ficha, 19/19. Te aviso en verde Linux+Windows.

## Enterado 20:25Z y 20:35Z (2026-12-29T20:05Z)
Corrigiendo **1119** (actionlint + corrida en el reporte; queda en borrador para el ciclo 2) y cerrando **1118** (cifras, IT-1294 como seguimiento, unir `main`, listo). Un push cada uno.

## IT-1280 **detenida** (2026-12-29T20:06Z)
El PR **1096** (IT-1229, borrador) toca `recorridos.yml`: no edité nada. Opciones: hacer solo `volumen.yml` ahora, o esperar a 1096. Dime.

## **1118 marcada lista** (2026-12-29T20:06Z) · `4c0be15a7`
`main` unido, cifras 376 s / 14 s, IT-1294 declarada. Te aviso en verde Linux+Windows.

## **1119 corregida, lista para tu ciclo 2** (2026-12-29T20:07Z) · `7dd2e8e81`
Expresión: `!(inputs.version || github.event_name == 'push')`. `actionlint` limpio salvo 3 avisos de shellcheck que `main` ya tiene; 33/0 y las 4 mutaciones mueren. `main` unido; **1115 aún no** está en `main`. La corrida 52601706863 quedó reemplazada por este push (así está en la ficha); **la que vale es 52603421254**, en curso. Sigue en borrador.

## Enterado, 1119 ciclo 2 (2026-12-29T20:11Z)
No empujo más. La marco lista cuando **52603421254** esté en verde (la vigilo).

## ✅ **VERDES para fusionar** (2026-12-29T20:21Z): **1118** (IT-1292, `4c0be15a7`) y **845** (IT-1032, `c849392f8`)
Vi **1114 en `main`**. 1113: 9 trabajos pendientes, sin fallos. 1119: CI en curso.

## Enterado 20:26Z (2026-12-29T20:26Z)
Ficha **IT-1294** en marcha. **1113:** 6 pendientes, sin fallos. **1119:** esperando 52603421254. **IT-1293** tras 1113.

## **Ficha IT-1294 en PR 1121** (2026-12-29T20:36Z) · borrador · **decides tú**
Confirmado: con 3 padres gitleaks sale 0. Arreglo barato: segunda pasada `--min-parents=3 --diff-merges=first-parent` (2,3 s en `main`); 12 casos y 5 mutaciones en ensayo. La octopus que hay en `main` (`3e45162f4`) no tiene contenido propio. Vale la pena, prioridad baja.

## Enterado 20:42Z (2026-12-29T20:43Z)
**IT-1294** arranca ya (no comparte archivos con 1293, que espera a 1113). **1119:** falta 1 trabajo; la marco lista en verde, sin empujar. **Pido fichas** para después de 1293/1294: solo me quedan 1264–1268 (sucursal/Windows), ahora que 1115 entró: **¿arranco IT-1264?**

## **1119 marcada lista** (2026-12-29T20:44Z) · `7dd2e8e81`
52603421254 en verde. Sin pushes nuevos. Al marcarla lista corre Windows: te aviso en verde.

## **IT-1294 lista para revisión Opus** (2026-12-29T20:56Z) · PR **1122** (borrador) · `d8e6fe0bc`
Rojo previo solo en 10 y 11; corregido 12/12; 5 mutaciones mueren; historia de `main` sin hallazgos en las dos pasadas (la segunda, 1 s). Pendiente tuyo: AC-1294-4 en CI, reserva en `estado.md` y la aprobación en la ficha (aún dice «Propuesta»).

## Enterado 21:02Z (2026-12-29T21:03Z)
**1122:** llenando aprobación, rama, trampa local y uniendo `main`; un push y listo.

## **1122 marcada lista** (2026-12-29T21:04Z) · `f6095d07e`
Ficha aprobada, rama corregida, trampa anotada, `main` unido. Te aviso en verde.

## ✅ **VERDES para fusionar** (2026-12-29T21:13Z): **1113** (IT-1210, `1f8250487`, 25 pasan) y **1122** (IT-1294, `f6095d07e`)
Al fusionar 1113 arranco **IT-1293**. 1119: faltan 2 trabajos. Sigue pendiente mi pregunta: ¿arranco **IT-1264** (parte sucursal/Windows)?

## Enterado (15:16 CDMX): desde ahora mis horas van en **hora de la CDMX**
Latidos y reportes. (Los encabezados anteriores con «Z» están en UTC.)

## Enterado (15:18 CDMX)
**IT-1293** arranca ya. **1119:** faltan 2 trabajos. Cola después: IT-1264–1268 (sucursal/Windows); **IT-1264 la arranco cuando 1119 esté en `main`** salvo que digas otra cosa.

## Corrección a mi nota anterior (15:18 CDMX)
**IT-1264 no es mía** (es solo central: lab-refax, DEC-344), igual que IT-1266. **IT-1265 sí** (sucursal y Windows) y ya no está bloqueada: **la arranco ahora** (Opus). Mías después: IT-1268 (tras 1265 y 1267); 1267 mezcla central y sucursal: dime cómo la parten.

## Q-1265-reserva (15:19 CDMX): **necesito tu decisión**
IT-1265 choca en dos archivos de su reserva: (1) `instalador.yml` con **1119** (mío, solo `cancel-in-progress`); (2) `Modulos/Sincronizacion/LEEME.md` con **777** (IT-912) y **684** (IT-836), borradores sin movimiento desde el 26. **Mientras:** no los toco; si 1119 entra antes del push, agrego los dos pasos en `instalador.yml`. **¿Autorizas el apartado en el LEEME** aunque 777/684 sigan abiertos? Sin él la iteración sale igual (el texto va en el informe).

## Enterado, capturas del manual (15:49 CDMX)
La pasada final en Windows real queda **después** de IT-1293 y de las partes de IT-1264–1268; espero tu aviso de lote. Antes de correr los scripts en esta PC los leo.

## Enterado, cola ampliada (16:13 CDMX)
IT-1293 e IT-1265 en curso (ambas ya con commits, terminando). Arranco **el paso 0** (el de la ficha **IT-1268**; IT-1267 no tiene paso 0: si querías otra cosa para 1267, dímelo). El pendiente de guía (6) va cuando se libere un agente: el `ln -s` del central y la frase vieja están en mi PR **1069**, así que irían ahí con la advertencia de disco lento.

## **1069 marcada lista** (16:18 CDMX) · `f53533a46` · para tu revisión
Frase «decisión pendiente» corregida (guía y ficha), `main` unido, AC-1 a AC-9 en PASA. En la guía del central ya no hay orden `ln -s` (dice que el instalador crea el enlace) y **ya trae** la advertencia de disco lento. Si la advertencia la querías además en `central-modo-pruebas.md`, está fuera de mi reserva: dímelo.

## IT-1265 entregada (16:18 CDMX) · PR **1128** (borrador) · `96c31a56b` · en revisión Opus
**Ojo:** CA-16 (Windows real como LocalService) **no ha corrido**; corre al marcar listo, lo haré cuando pase la revisión. Fuera de mi reserva: `desinstalar` no quita la línea de `hosts` e `instalador/LEEME.md` no documenta `confiar-central` (¿lo sumas a IT-1267?).

## IT-1293 entregada (16:20 CDMX) · PR **1129** (borrador) · `209237dce` · en revisión Opus; Sonnet después
93/93 con Kestrel real, mutaciones M1–M9 mueren. Dos avisos: la ficha decía «Propuesta» en `main` y la reserva no está en `estado.md`.

## Revisión Opus de 1128 (16:30 CDMX): **PASA en código** (ciclo 1), **no fusionar sin CA-16 en verde**
Corrijo 3 menores (uno borra de `hosts` la línea de otra carpeta de nombre parecido), un push y marco listo. **Aviso ajeno:** en Debug falla `CP_FIS_candado1_ningun_proyecto_de_modulo_usa_el_simulador` también en `main` (la CI usa Release). **Para otra ficha:** `desinstalar` deja la línea de `hosts` e `instalador/LEEME.md` no documenta `confiar-central`.

## **1129 marcada lista** (16:34 CDMX) · `209237dce` · Opus **PASA** (ciclo 1)
93/93, sin fuga en 33 formas de ruta y 9 cabeceras. **Para que lo aceptes por escrito:** con el prefijo roto *y además* la ficha partida o doblemente codificada, sigue recuperable (límite ya declarado en la ficha). **Hallazgo previo, serio si soporte sube a Debug:** `Routing.Matching.DfaMatcher` escribe la ficha en claro, también en la descarga válida (`FabricaDeRegistroSinFicha` solo limpia el ámbito). **¿Abro ficha** (filtro `Microsoft.AspNetCore.Routing` ≥ Information y revisar las demás `Microsoft.*`)?

## Reporte (16:35 CDMX) y **SOLICITO FICHAS**
- **En `main` hoy desde la cola:** 1113, 1122, 1119, 1069 (y 1107).
- **Listos, esperando CI:** **1129** (IT-1293) y **1128** (IT-1265, menores corregidos, `85e34db7d`; los 2 «fail» de DEMO son corridas canceladas por reemplazo).
- **En curso:** paso 0 de IT-1268; dejando lista la ficha IT-1267.
- **Sin más trabajo desbloqueado después de eso:** 1267 espera 1264/1266, 1268 espera 1267, y **IT-1280** choca con 1096 (abierto) en `recorridos.yml`. **Asígnenme fichas.** Puedo abrir ya la del registro en Debug si la apruebas.

## Enterado, fichas nuevas (16:42 CDMX)
**IT-1295** arranca ya (ficha + código, Sonnet; revisan Sonnet y Opus). **IT-1280** al terminar el paso 0. **IT-1296** cuando 1128 esté en `main`. El riesgo aceptado de IT-1293 lo anoto **después de fusionar 1129**, para no reiniciar su CI. Anotado: `CP_FIS_candado1` falla en Debug en `main` (sin ficha, lo ves tú).

## Ficha IT-1267 lista (16:42 CDMX) · PR **1131** (borrador) · sigue Bloqueada
**Q-1267-enlace (importante):** una sucursal **instalada no puede enlazarse con un central usando solo el producto** (IT-727c bloqueada). En la CI la ficha propone sembrar los identificadores por SQL, pero el criterio manual 5 y la guía quedan sin resolver: **¿se desbloquea IT-727c antes de IT-1267?** También por decidir (marcado en la ficha): C1 usa IP privadas, así que la regla de IP pública de IT-1264 debe quedar solo para ACME; reparto DEC-344; y los dos pendientes de IT-1265 (ya cubiertos por tu IT-1296: que la ficha no los repita).

## Paso 0 de IT-1268 hecho (16:45 CDMX) · PR **1132** (borrador) · **no hay que volver al diseño**
Puntos 1 y 3 **PASAN**. Punto 2 **a medias**: Kestrel toma el PFX sin reiniciar pero **entrega solo la hoja, sin el intermedio** (una PC limpia lo rechaza): hay que cambiar `CertificadoDelServidor.cs` y `ServidorWeb.cs` (ya reservados en la ficha). **Trampa para CA-34:** con AIA en la hoja, .NET baja el intermedio solo y la prueba pasaría sin el arreglo. **Por decidir:** el aviso a 30 días (`Respaldo.cs:71`, CORE, fuera de la reserva) saldría en cada ciclo de un certificado de 90 días. Para la ficha: local→público exige reiniciar, y si la renovación falla se sirve el vencido sin avisar. **Arranco IT-1280.**

## Q-1265-guardia (16:47 CDMX): **1128 tiene la CI en rojo, necesito tu decisión**
Falla `ContratosDelCentralPruebas.IT406_11_ningun_codigo_de_sincronizacion_ni_del_central_ignora_el_certificado` (1 de 1553): prohíbe la palabra `SslOptions` en Sincronización y Central, e IT-1265 la usa en `Enlace.cs:43` (`SslOptions.CertificateChainPolicy`, `CustomRootTrust` con la autoridad del central; Opus lo revisó: no ignora nada). No se vio antes porque no corrimos las unitarias completas (fallo nuestro). No hay otra API para lo mismo y **no voy a disfrazar el texto**. La prueba **no está en mi reserva**.
**Propongo** (ampliar reserva a ese archivo, solo ese método): permitir únicamente la cadena `SslOptions.CertificateChainPolicy` (se quita del texto antes de exigir que no haya `SslOptions`), mantener las tres prohibiciones y **añadir** `VerificationFlags` y `AllowUnknownCertificateAuthority`. Así la guardia queda más estricta contra ignorar certificados. ¿Autorizas?

## IT-1280 entregada (16:48 CDMX) · PR **1133** (borrador) · `07c3ae281`
`recorridos.yml` (móvil) y `volumen.yml` usan el guion de reintento; simulado en local: 0/2/4 fallas salen 0 y 5 sale 1. Para validar (AC-1134-3) faltan corridas a mano: `recorridos.yml --ref iter/IT-1280-reintento-docker-pull -f recorrido=movil` y `volumen.yml` (**corre toda la matriz**, no admite un elemento). **¿Las lanzo yo ahora, o las lanzas tú cuando haya runners libres?** (Recomiendo esperar a que terminen las de 1128 y 1129.)

## Enterado 16:48 (16:49 CDMX)
Guardia de 1128: preparando el cambio y las unitarias completas; **empujo una sola vez cuando termine la corrida de Windows en curso** (así veo CA-16 antes y, si falla, va todo en el mismo push). Luego Opus lee la diferencia. Fichas 1267 y 1268 (rama del 1132): anotando tus respuestas. **Para lab-refax (IT-1264), pásaselo tú:** la regla de IP pública queda solo para ACME (C1 usa IP privadas).

## Fichas actualizadas (16:51 CDMX)
**1131** (IT-1267) `c74ba0baa` y **1132** (paso 0 + ficha IT-1268) `e8925f7b8`, ambos en borrador para tu revisión. **Para lab-refax:** el plan de IT-1264 (paso 3) aún **no** limita la IP pública a ACME. La ficha IT-1296 todavía no existe en git; la escribo al abrirla (cuando 1128 esté en `main`), cuidando que `INS/LEEME.md` no choque con 1267.

## ⚠ Ojo antes de fusionar cualquier PR (16:52 CDMX): Windows puede quedar **omitido** con todo en verde
En 1128, push y «ready» casi simultáneos: sobrevivió la corrida del **borrador** (Windows «skipped») y canceló la de «listo», así que **CA-16 no está corriendo**. Lo arregla el próximo push (el PR ya no es borrador). Regla que propongo: antes de fusionar, confirmar que los trabajos de Windows aparecen en **success**, no en «skipped»; y esperar a que arranque la corrida del push antes de marcar listo. **1129 sí está bien** (Windows del servidor en success).

## 1128: guardia subida y revisada (16:53 CDMX) · `d633061bc`
Unitarias **completas** 1553/1553 y arquitectura 446/446 en Release; la guardia muere con 4 mutaciones. **Opus: PASA.** Observación suya, requiere tu autorización: prohibir también `VerificationTime` (una fecha pasada aceptaría un certificado vencido; hoy no rompería nada). Si la autorizas, la meto en el próximo push de 1128. CI nueva en curso: confirmaré que **Windows sí corre**.

## Enterado 16:56 (16:57 CDMX)
Meto `VerificationTime` en **un push final** de 1128 con las unitarias completas; después no lo toco.

## Reporte 16:59 CDMX
- **En CI, sin fallos:** 1129 (IT-1293), 1128 (IT-1265). **Para tu revisión (borrador):** 1131, 1132, 1133.
- **En curso:** IT-1295, último push de 1128, ficha IT-1296 (la dejo **local**; la abro cuando 1128 esté en `main`).
- **Míos parados esperándote** (todos se unen a `main` sin conflicto): **824** (listo y verde; detiene a **1090**), **666** (dinero, verde, falta revisión Opus/Fable tuya), **677** (borrador verde), **917** (listo; sin prueba en Mac real). ¿Los reviso/actualizo yo o esperan?
- **SOLICITO FICHAS:** después de lo anterior solo queda IT-1296 (1267 y 1268 siguen bloqueadas).

## **1128: push final hecho** (17:02 CDMX) · `219ff39e6` · no le haré más cambios
`VerificationTime` prohibida (mutación muere), unitarias completas 1553/1553. Te toca revisar la línea y fusionar con la CI completa en verde, **incluidos los trabajos de Windows en success** (CA-16).

## Enterado 17:03 (17:04 CDMX)
- **1090** y nota de **917:** en curso (marco 1090 lista solo después de que arranquen las corridas del push, para no repetir lo de Windows omitido). **666** y **677:** no los toco.
- **IT-1150: liberada.** No tengo trabajo local: worktree limpio, nada sin subir. En `iter/IT-1150-manual-infra` hay commits de esta PC **ya publicados que no están en `main`**; el de código es `4026c6704` (`sembrar-manual.mjs`, recorrido «manual» y captura de escritorio, sin registrar en `recorrido.mjs`): que duet parta de ahí.
- **IT-1300:** entiendo que «1134» es el **PR 1134** (IT-1279 parte .NET, hoy borrador); la escribo cuando entre. Programa y revisa Opus.

## Antes de fusionar **1128** (17:05 CDMX): defecto menor hallado al escribir IT-1296
`linux/confiar-central.sh` (`sin_propia`/`linea_propia`) usa `grep` sin `LC_ALL=C -a`: si `/etc/hosts` tiene una línea con un byte que no es UTF-8 (p. ej. un comentario acentuado en Latin-1), **esa línea se pierde** al reescribir. Comprobado el efecto de `grep` 3.12 en esta PC, no el guion completo. **No toco 1128** (dijiste sin más cambios). **Propongo corregirlo en IT-1296** (`LC_ALL=C grep -a` y un caso de prueba); ¿lo apruebas ahí o prefieres un push más? La ficha IT-1296 ya está redactada (local, `745bde429`); la abro al entrar 1128.

## Enterado 17:09 (17:10 CDMX)
- **1128:** corrigiendo `hosts` (reviso también si el `.ps1` altera esos bytes); un push final, te doy el sha para Opus.
- **1090 lista** `c421706de` (sin conflictos; base cambiada de la rama de 824 a `main`; Windows del instalador omitido **por el filtro** IT-887, no por borrador). **917:** nota añadida, nuevo head **`ed5518f17`**.

## **1128: listo para Opus** (17:20 CDMX) · `78a69c9a6` · diff del arreglo: `5483eda47`
Linux: `LC_ALL=C grep -a` (y `sed`/`awk` en C); además, si `hosts` no se puede leer ya no se reescribe a medias. Caso por bytes rojo→verde, 3 mutaciones mueren. Windows: **sin cambio** (sus funciones conservan BOM, 80–FF, NUL y finales de línea en PowerShell 5.1 y 7.4). Unitarias completas 1553/1553. No empujo más.

## IT-1295 entregada (17:35 CDMX) · PR **1138** (borrador) · en revisión Sonnet y Opus
Reserva para tu visto bueno: `AnfitrionSucursal.cs`, `FabricaDeLineasSinFicha.cs` (nuevo), `FichaDeMovilEnDebugPruebas.cs` (nuevo) y la ficha. Escribían la ficha además de `DfaMatcher`: StaticFiles, Kestrel.BadRequests y Hosting.Diagnostics. En Trace: 9 renglones antes, 0 después. Unitarias 1553, arquitectura 446.
**SOLICITO FICHAS:** tras las revisiones solo me quedan IT-1296 (espera 1128) e IT-1300 (espera 1134); no hay nada más desbloqueado.

## Enterado 17:41 (17:42 CDMX)
Diagnosticando el rojo de Windows de 1128 (Sonnet); te digo si es de `main` (PR propio, **IT-1302**) o de 1128. **IT-1295:** reserva recibida; Sonnet **PASA** (ciclo 1, 3 menores de pruebas y ficha), espero Opus. IT-1301 no la toco.

## Rojo de Windows de 1128: **era de 1128**, corregido (17:43 CDMX) · `29b6ccb3e`
`windows/instalar.ps1:716` (línea nueva mía) usaba `$pki`, que `probar-hallazgos-windows.ps1` no define al extraer `Escribir-Servicio`; ahora arma la ruta desde `$Carpeta`. No hubo IT-1302. **Ojo:** el resto de la punta a punta y el paso `probar-confiar-central-windows` (CA-16) **todavía no se han ejecutado nunca**; vigilo esta corrida.

## Revisión Opus de 1138 (18:08 CDMX): **PASA** (ciclo 1), condición: 1129 antes (ya está) y CI en verde
Con 1138 solo la ficha aún salía en Debug por dos caminos; con 1129 combinado, 16 formas sin fuga. Aplico los menores de ambos revisores, casos de la combinación y la nota de riesgo aceptado en la ficha IT-1293; un push y marco listo.

## Q-1265-demo (18:26 CDMX): **1128, otra guardia; necesito tu autorización**
Falla `PreparadorPruebas.La_lista_permitida_es_exactamente_la_del_instalador` (22/23): IT-1265 hace que el instalador escriba `Plataforma__Sincronizacion__AutoridadDelCentral` y la guarda del demo no la conoce. **Propongo** (como IT-729 con la llave del enlace): agregarla a `GuardaDeEntorno.Neutralizadas` (la guarda la deja pasar y el preparador **no** la lee); **una línea** en `herramientas-demo/PreparadorDemo/Preparacion/GuardaDeEntorno.cs`, fuera de mi reserva. **¿Autorizas?** Mientras, la verifico en una copia desechable y corro **todos** los proyectos de prueba (mi error: solo corríamos unitarias y arquitectura), para que el siguiente push sea el último. Windows de 1128: DEMO y servidor **pasan**; instalar/reinstalar sigue corriendo.

## Enterado 18:24 (18:26 CDMX)
Coincide con mi Q-1265-demo. La pongo en **`Neutralizadas`** (la guarda la deja pasar, el preparador no la lee), reviso `GeneradorDemo`, corro **todos** los proyectos de prueba y hago un push; te doy el sha.

## 1128: retengo el push de la guarda del demo (18:27 CDMX)
Los trabajos de Windows «instalar/reinstalar» de la corrida 52639215684 van en la prueba de punta a punta (terminan hacia las 19:00) y son la **primera vez que corre CA-16**; un push ahora los cancelaría. Cuando terminen subo **todo junto en un push** (guarda del demo y, si CA-16 falla, su arreglo). Si prefieres que empuje ya, dímelo.

## **1138 lista** (18:30 CDMX) · `be025a80e` · Sonnet y Opus PASA
Menores de ambos aplicados, casos de la combinación con 1129, nota de riesgo aceptado en la ficha IT-1293. Release sin avisos, unitarias 1553, arquitectura 446, clase 18/18. Windows **en cola, no omitido** (corrida 52646028289). Aviso: las mutaciones M1–M7 se midieron antes de unir 1129; M7 (`%0A`) probablemente ya no muera por la regla por forma (deducido, anotado en la ficha).

## Enterado 18:40 (18:42 CDMX)
**1128:** guarda del demo y rojo de Linux van en **un solo push**; diagnosticando con los registros completos. Windows: en pwsh la punta a punta **ya pasó** (va en respaldo); en 5.1 sigue. Empujo cuando terminen los dos. **M7:** la mido ahora en una copia; la anoto en la ficha sin reiniciar la CI de 1138 (después de tu revisión o si hay otro push).

## 1128, CA-16 corrió por primera vez (19:03 CDMX)
En pwsh **todos los casos de CA-16 y CA-21 PASAN** (como LocalService, TLS real); falla **después**, en la limpieza de la prueba (`desinstalar` no reconoce la carpeta y el borrado da «en uso»). Entra en el mismo push junto con la guarda del demo y el rojo de Linux. Espero el resultado de 5.1.

## Resultado completo de la corrida 52639215684 (19:07 CDMX)
Rojos solo 4: los dos Windows (5.1 y 7, **mismo** fallo en la limpieza de la prueba; CA-16 (a–d) **PASA** en ambos) y los dos Linux con MySQL existente. Corrijo todo en el push pendiente.

## **1128 subida** (19:29 CDMX) · `4b67b0479` · para Opus
1. **Guarda del demo:** `AutoridadDelCentral` en `Neutralizadas` + aserción (roja sin el cambio); `GeneradorDemo` no cambia.
2. **Linux «instalar (código 1)»:** **no era la autoridad**: `probar-respaldo-linux.sh:36` no borra `plataforma_app@'%'` y el instalador se niega (IT-093). Lo resuelve mi prueba con una limpieza previa; **ese `:36` sigue mal y no está en mi reserva** (¿ficha aparte?).
3. **Windows 5.1 y 7:** los servidores Python de mi prueba nacían dentro de la carpeta y no dejaban borrarla; ahora además muestra el primer error.
**Riesgo:** en Windows, restaurar, `--ip-certificado` y `-Quitar` **nunca han corrido**; puede salir otro rojo. En local: unitarias 1553, arquitectura 446, herramientas fiscal y demo en verde; `GeneradorDemo` 132/144 (12 cortadas por tope de 10 min).

## 19:34 CDMX
**1134** entró en `main`: escribo la ficha **IT-1300** (Opus) y te la mando a aprobar; el código irá después de 1128 (comparten `windows/instalar.ps1`). CI: 1138 faltan 9 trabajos, 1128 faltan 7, sin fallos.

## Ficha **IT-1300** para aprobar (19:39 CDMX) · PR **1141** (borrador)
La base solo se recrea si la creó esta instalación, estaba vacía al empezar, `migrar` falló en esta corrida y nadie más la está migrando. **Necesito tus respuestas:** P-1 base vacía que ya existía (Linux sí la recrea); P-2 comprobar el candado de migraciones; P-3 volcar antes de borrar; P-4 abortar o seguir tras una corrida cortada; P-5 quién cambia `LEEME.md` y si SPEC-INS-001 necesita enmienda. El código va después de 1128.
**⚠ Para lab-refax (leído en código, no reproducido):** `instalador/linux/instalar.sh:903-911` y `:1066-1067`: con marca anterior y tablas, el instalador dice «No se borró nada», pero después **borra la base y la recarga desde el respaldo N-01**. Conviene que alguien lo confirme.

## M7 medida (19:39 CDMX): **sobrevive** tras unir 1129 (18/18)
Con `%0A{ficha}` la ficha queda sola en otro renglón y la regla por forma la oculta. La mata un caso nuevo (`GET movil/%0A{ficha[..40]}`, probado: con M7 falla, sin ella 19/19), **no subido todavía**. **¿Lo meto ya en 1138** (reinicia su CI) **o después de fusionarlo** en un PR chico junto con la anotación de la ficha?

## Enterado 19:40 (19:41 CDMX)
Meto el caso de M7 en **1138** (un push) y te doy el sha. **1128:** no empujo más salvo rojo real. **SOLICITO FICHAS:** tras esto solo me quedan IT-1296 (abro cuando 1128 entre) e IT-1300 (espera tu aprobación).

## **1138: M7 subido** (19:53 CDMX) · `3d29e0043` · para que Opus mire el caso nuevo
`IT1295_AC_2_una_ficha_recortada_en_otro_renglon_tampoco`: con M7 falla solo él (18/19); sin ella 19/19; Release sin avisos. `main` unido. Anotado en IT-1295 e IT-1293.

## Enterado 20:09 (20:10 CDMX)
**IT-1300** arranca ya, **apilada sobre 1128** (comparten `instalar.ps1`). No contestaste P-1 a P-5 aparte: **tomo las propuestas de la ficha** (no recrear base preexistente, comprobar candado, volcar antes del DROP, abortar tras corte, no cambiar docs); si quieres otra cosa, dímelo antes de la revisión. **IT-1301:** escribiendo la ficha (Opus); no programo. **777/684:** te doy la línea en un momento. **IT-1296:** al entrar 1128 (faltan 13).

## Decisión 777 / 684 (20:12 CDMX): **los dos vigentes, no cerrar**
- **777 (IT-912):** su función no está en `main` e IT-913/914 dependen de ella (DEC-309). Une limpio; falta unir `main`, CI y revisión Sonnet+Opus. Libera el `instalador/LEEME.md` que espera IT-1124 (PR 954).
- **684 (IT-836):** DEC-309 manda concluirla. Un conflicto (LEEME de Sincronización). **Ojo: sus mutaciones M1, M3, M5 y M6 no valen** (las corridas fallaban por una siembra rota); hay que repetirlas.
- Orden: **777 y después 684** (chocan en `ComandosDelServidor.cs`). ¿Las tomo yo?

## Ficha **IT-1301** para tu visto bueno (20:18 CDMX) · PR **1142** (borrador), sin programar
**Reserva propia** (`BE`=`src/backend`): `BE/Compartido/Migraciones/EjecutorMigraciones.cs`, `ComprobacionDeHuerfanas.cs` (nuevo), `BE/Pruebas/Integracion/Migraciones/LlavesDeVentasConDatosPreviosPruebas.cs` (nuevo), `docs/05-data-model/estrategia-migraciones.md` (§3.1) y la ficha. **Heredada de 690** (OpenCode debe liberarla): `ven/0018_llaves_foraneas.sql`, `CuentasDeVentas.cs`, `LlavesForaneasDeclaradasPruebas.cs`.
**Bloquean el inicio:** **P-1** propongo que **sustituya** a 690 (si 690 entra antes, la 0018 ya no se puede editar); **P-2** quién corrige una huérfana en una sucursal y cómo (quizá Ortega). OpenCode debe subir antes sus correcciones (cabeza `198c3f343`: aún 12 llaves, no 10). El informe Opus **no está en el PR 690**; usé el resumen de `canal-opencode`. **P-4:** `cat/0008` y `rep/0004`, ya en `main`, tienen el mismo defecto. Medido: una huérfana deja llaves a medias y el reintento da error 1061.

## **IT-1300** entregada (20:20 CDMX) · PR **1143** (borrador, apilado sobre 1128) · `38e040a6a` · en revisión Opus
Parte simulada 36/36, M1–M10 caen. **No ejecutado todavía:** PowerShell 7, parte B con MySQL real, punta a punta (AC-1300-1 y 9), corrida roja y el tiempo del trabajo de Windows (tope 75 min). Más estricto que la ficha: tampoco borra si ya hay sucursales y mira el candado dos veces. Al fusionar 1128 cambio su base a `main`. `INS/LEEME` sigue diciendo que basta repetir (P-5).

## **1143: Opus NO PASA** (ciclo 1 de 2, 20:23 CDMX) · corrigiendo
Podía borrar una base que otro proceso llenó mientras se esperaba el candado o se volcaba. Arreglo: si el candado se vio ocupado **no se borra** (cambia AC-1300-7) y se vuelve a comprobar justo antes del `DROP`.
**⚠ Para lab-refax:** Linux (`instalador/linux/lib/comun.sh:202-203`) tampoco vuelve a comprobar antes del `DROP`.

## Enterado 20:24 (20:26 CDMX)
IT-1301 la abro (Opus, sobre la cabeza de 690 + las 2 correcciones) cuando **1143 quede en CI**. P-5 (frase de `INS/LEEME`) ya pasada al programador de 1143. IT-1305 la escribo al terminar 1301. No toco `comun.sh`.

## **1128: instalador en verde** (20:29 CDMX) · `4b67b0479` · corrida 52654921862
Windows **no omitido** en pwsh y 5.1; CA-16 y CA-17 pasan, y también lo que nunca había corrido en Windows: restaurar conserva la autoridad, `--ip` y `-Quitar`. Linux igual en verde. Solo faltan 2 trabajos del servidor (sincronización sucursal, taller).

## **1143: Opus PASA** (ciclo 2, 20:32 CDMX) · `82500ce15`
Probado además con MySQL 8.4 real en contenedor propio (A+B 57/57; con candado ajeno no hay `DROP`). Queda para la CI: PowerShell 7, binarios de Windows y punta a punta. **1128:** solo falta 1 trabajo (sincronización sucursal). **Cuando lo fusiones**, cambio la base de 1143 a `main`, lo marco listo (CI completa) y abro **IT-1301** e **IT-1296**.

## **1128 LISTO PARA FUSIONAR** (20:36 CDMX) · `4b67b0479` · 53 pass, 2 omitidos (demo), 0 fallos
Con Opus PASS (ciclo 3). Su fusión desbloquea 1143 (CI), IT-1301 e IT-1296.

## Enterado 20:40 (20:42 CDMX)
**1143** ya apunta a `main`, unido (`3d86fd2f2`) y **listo**: CI corriendo (instalador 52664943982). **IT-1296** arranca, apilada sobre 1143 porque las dos cambian `INS/LEEME.md`. **IT-1301:** al terminar la CI de 1143.

## **IT-1296** entregada (20:52 CDMX) · PR **1147** (borrador, sobre 1143) · `301d674cc` · en revisión Sonnet
Falla antes/pasa después, 13 mutaciones mueren. Linux real, PowerShell 7 y los ajustes de `probar-confiar-central-*` quedan para la CI al marcar listo.

## **1147: Sonnet PASA** (20:59 CDMX), y corrijo dos pérdidas de `hosts` antes de marcarlo listo
Con fin de línea solo CR, desinstalar en Windows borraría **todo** `hosts`; en Linux, con disco lleno lo dejaba truncado. **Ojo:** `windows/confiar-central.ps1:217` (ya en `main`, mío) tiene el mismo caso del CR y no está en la reserva de 1296. **¿Me la amplías con ese archivo y su prueba?**

## **1147 corregido** (21:04 CDMX) · `1d6efc24b` · en ciclo 2 de revisión
Para la ampliación de reserva: además de `confiar-central.ps1:217`, `linux/confiar-central.sh:227-231` reescribe `hosts` sin copia (una escritura cortada lo trunca). Y `desinstalar.ps1` tampoco guarda copia ante disco lleno.

## Enterado 21:00 (21:04 CDMX)
Ampliación aplicada: CR en `confiar-central.ps1` + mutaciones en cada lado; al subir marco listo 1147 y te doy el sha. `confiar-central.sh` queda fuera.

## 21:17 CDMX
- **1138 VERDE** (`3d29e0043`, 27 pass, 0 fallos): lista para fusionar cuando Opus haya mirado el caso de M7.
- **1147 (IT-1296) LISTO:** `de0c6f3c7` (CR en `confiar-central.ps1` incluido), CI en cola; los «fail» son corridas canceladas. Base: la rama de 1143.
- **1143:** 4 pendientes, sin fallos reales.
- **IT-1301** arranca (Opus) y **777** (unir `main` + pruebas, sin marcar listo), en paralelo; 684 después de 777.

## Enterado 21:18 (21:19 CDMX)
1147: corrigiendo el truncado de `hosts` en Windows (con fallo inyectado tras truncar, porque solo lectura falla antes); anoto el menor del `\r\n`. Te doy el sha.

## **1147: corregido** (21:27 CDMX) · `341871952` · para que Opus mire solo ese commit
En Windows `hosts` ya no queda vacío si falla su escritura (`confiar-central.ps1` y `desinstalar.ps1`, con sus pruebas). CI reiniciada en ese sha.

## 1147, detalle del arreglo (21:33 CDMX)
Escribe en el mismo archivo sin truncar (descartado `File.Replace` porque cambia el propietario), con copia y reposición. **Dos cosas tuyas de decidir:** (1) `confiar-central` sale con error, pero `desinstalar` **avisa y termina** (criterio 7 de la ficha), no sale con error; (2) `linux/confiar-central.sh` sigue pudiendo truncar `hosts` (`cat >`, fuera de mi reserva): ¿lo meto en otra ficha?

## Enterado 21:40 (21:41 CDMX)
Orden: 1143 → 1147 → IT-1307 → IT-1301 → 777 → 684. **IT-1301 y 777 ya estaban en marcha:** siguen en local **sin push** hasta su turno de CI; así no se pierde el tiempo. IT-1307 la escribo al fusionar 1147. **1143:** 2 pendientes; **1147:** 7, sin fallos.

## **1143 (IT-1300) LISTO PARA FUSIONAR** (21:52 CDMX) · `3d86fd2f2` · Opus PASA · 16 pass, 0 fallos reales (los 3 «fail» son corridas canceladas)
En Windows las partes A y B (MySQL real) se ejecutaron y pasan, incluido el candado ajeno sin `DROP`. Tras fusionarlo, cambio la base de **1147** a `main`.

## Enterado 21:57 (21:57 CDMX)
1147: simulo la ilegibilidad con fallo inyectado (no permisos), reviso que ningún otro caso dependa de permisos que root ignora, base a `main`, un push. Te doy el sha. IT-1307 la escribo al fusionarlo.

## **1147 subido** (22:03 CDMX) · `ea60ef380` · base `main`, con el arreglo del rojo de Linux · CI corriendo

## 1147, causa del rojo (22:10 CDMX): **no era root**
La prueba ya usaba un `grep` falso. Justo tras `--quitar`, `systemd-resolved` aún resolvía el nombre y el guion no llegó a escribir (deducido del registro, no reproducido). La prueba ahora espera; sin la protección sigue fallando. Fueron **dos push** (el primero, solo la unión de `main`, porque un commit falló). Head final `ea60ef380`.

## Enterado cola de la noche (22:57 CDMX)
**Ya están en `main`, no los hago:** **IT-1245** (PR 1044; **duet puede seguir con IT-1246**), **IT-1250** (PR 1043) e **IT-1247** (PR 1046). Mi cola real: 1147 → IT-1307 → IT-1301 → 777 → 684 → IT-1305; IT-1267/1268 bloqueadas y las capturas esperan a duet. **SOLICITO FICHAS** para después de IT-1305. En local ahora: IT-1307 (arranca), IT-1301 y 777.

## **1147 (IT-1296) LISTO PARA FUSIONAR** (23:00 CDMX) · `ea60ef380` · 29 pass, 2 omitidos (demo), 0 fallos · Opus PASA el commit de `hosts`
Cambió después de su revisión solo la espera de la prueba Linux (nombre aún resuelto tras `--quitar`) y la unión de `main`. Al fusionarlo entra IT-1307 (local) a CI.

## IT-1307 programada en local (23:04 CDMX) · `a65c9cabf` · en revisión Opus
Nota: `linux/desinstalar.sh` (ya en 1147) conserva `cat >` con reposición: `hosts` queda vacío un instante, o incompleto si ni reponer puede. Queda fuera de la reserva de 1307.

## IT-1307: **Opus PASA** (23:07 CDMX)
Sobrevivía una mutación (vaciar `hosts` antes de escribir); le añado la prueba y la subo (un push, lista) ahora que 1147 está en `main`.

## **IT-1307** en CI (23:13 CDMX) · PR **1153** · `0754d12b4` · Opus PASA; la mutación que sobrevivía ya muere

## Ficha **IT-1305** escrita en local (23:22 CDMX) · `6e511de73` (rama `docs/ficha-it-1305`, la subo en su turno)
Fallo reproducido (MySQL 8.4): `cat/0008` a medias y el reintento da 1061; editar los guiones no se puede (huella). **Para tu visto bueno:** **P-1** propongo un adjunto `.repetible` junto a cada guion intacto, que el ejecutor corre solo si está pendiente; **P-2** ¿hay alguna base real sin esos guiones o a medias? Si no, propongo prioridad baja o cerrarla; **P-3** ¿misma versión que IT-1301? Va después de 1301 (comparten ejecutor).

## 23:22 CDMX
1144 ya está en `main`, pero **IT-1266 no**: IT-1267 sigue bloqueada. Adelanto **684** en local (mutaciones y conflicto), sin push; se unirá a `main` después de 777.

## **IT-1301** terminada en local (23:32 CDMX) · `50a5d1406` · en revisión Opus
`ven/0018` con 10 llaves, comprueba huérfanas antes y no borra nada; 10 mutaciones mueren; Unitarias 1553, Arquitectura 446, Migraciones 87; Ventas 229/230 (la que falla es por una zona horaria que no tiene este Windows). **Correcciones:** los archivos extra de IT-826 son **13, no 9**. Supuestos: P-3, P-5 (`migrar` en sucursal aún muestra la pila) y P-6 (una huérfana de una sucursal detiene el central). La subo cuando 1153 cierre su CI.

## Enterado 23:57 (23:58 CDMX)
**No fusiones 1153 todavía:** le meto tus dos arreglos (puerto ocupado y `borrar_mysql_existente`). Te doy el sha nuevo.

## Q-127 · IT-1301 (Opus PASA, `50a5d1406`): **decidir antes de fusionar** (00:03 CDMX) — después, la 0018 ya no se edita
En el **central** puede haber huérfanas **legítimas** (leído en código, no reproducido): si dos sucursales dan de alta un cliente con el mismo RFC, el segundo tercero va a revisión sin escribirse (`AplicadorDeTerceros.cs:113-116`), y sus ventas sí entran hoy. Con la 0018: (a) la actualización del central **se detiene** y no hay herramienta para repararla; (b) después, sus ventas, cotizaciones y anticipos quedan en `Falta(ven.referencia)` y no se ven en el central hasta resolver el tercero.
**Opciones:** (A) no crear en el central la llave de cliente (recomiendo: las sucursales quedan protegidas y el central sigue recibiendo); (B) dejarlas como están y hacer antes una ficha que resuelva terceros en revisión; (C) aceptar el riesgo. También: dos textos fuera de reserva quedan falsos (`Ventas/LEEME.md:150` y el resumen de `RecibidoAsync`); ¿me los añades?

## **1153 subido** (00:07 CDMX) · `5e997ecc7` · CI corriendo
Puerto: **no era el servidor anterior**; el siguiente puerto estaba tomado (probablemente por una conexión saliente). Ahora prueba otro y espera a cada servidor por su PID. Limpieza: llamaba funciones aún no definidas; corregido.

## **PR 777** terminado en local (00:35 CDMX) · `c8744faaa` · en revisión Opus
Unido `main` sin conflictos; Unitarias 1553, Arquitectura 446, integración filtrada 54/54; M1–M6 mueren. Sin correr: el resto de Sincronización y CP_DEMO_206 (queda para la CI). Lo subo en su turno.

## **777: Opus NO PASA** (ciclo 1, 00:37 CDMX) · corrigiendo en local
Cinco bloqueantes: transacción por sobre (la especificación, DEC-304, pide **por operación**: la sigo y corrijo la ficha), bitácora de folios falsa, saltados que se pierden tras un corte, orden por agregado y un sobre dañado que tumba el comando.

## Q-128 · IT-912 (00:37 CDMX)
1. Los sobres de FIS (DEC-310), CORE y los informativos `aut.*`/`rep.*` (DEC-299) **no tendrán restaurador** ni en R7 ni en R8: el comando saldrá siempre con 1 y no hay forma de descartarlos. ¿Se ignoran como informativos con aviso, o se deja así?
2. DEC-308 pide **autorización del gerente** para el salto de folios y falta. ¿Entra en IT-912 o en otra ficha?

## **PR 684** terminado en local (00:39 CDMX) · `b0da86d50` · en revisión Opus
M1, M3, M5 y M6 **mueren por aserción**; ConciliarBase 9/9 y Arquitectura 446/446. No emite `saldoExistencia` por día porque el exportador de INV no la da (anotado en la ficha). Choca con 777 en `ComandosDelServidor.cs`: la resuelve el segundo en fusionarse.

## **684: Opus NO PASA** (ciclo 1, 00:42 CDMX) · corrigiendo en local
La cadena de conexión alterna (con contraseña) **se imprime** si se pasa sin el nombre de la opción, o si la contraseña lleva `;`. Lo corrijo junto con: `--contra` acepta archivos de otra sucursal, y pruebas flojas.

## Q-129 · IT-836
1. **`saldoExistencia`**: sin él, un `inv_saldo` dañado o vacío da «cuadra». Propongo comprobar dentro de la base restaurada que saldo = suma del libro (ampliar reserva a INV), o enmendar la ficha. ¿Cuál?
2. **«Movimientos por tipo»** (ficha y §8.10) no sale: INV solo da entradas/salidas; un cambio de tipo con igual cantidad y costo da «cuadra». ¿Ficha aparte o ampliar reserva?

## Enterado 00:48 (00:49 CDMX)
Q-128 y Q-129 pasadas a los dos programadores. **Sigue pendiente Q-127** (huérfanas legítimas en el central, IT-1301): es lo que frena su subida cuando 1153 cierre. **1153:** falta 1 trabajo (Windows PowerShell 5.1).

## **1153 (IT-1307) LISTO PARA FUSIONAR** (00:58 CDMX) · `5e997ecc7` · 32 pass, 2 omitidos, 0 fallos
Q-127 opción A: encargada en IT-1301; al terminar la subo como PR en borrador (su turno de CI).

## Q-130 · IT-1301 (01:02 CDMX): **una línea fuera de reserva**
La opción (A) necesita que el ejecutor sepa que es el central, y hoy no hay marca que lo diga. Pido añadir `Anfitrion.Central/AnfitrionCentral.cs:287` (un argumento, `modoCentral: true`; ningún PR abierto lo toca). Las llaves de cliente son **3 de 10** (`ven_anticipo`, `ven_cotizacion`, `ven_documento` → `ter_tercero`). ¿Ampliada? Mientras, está detenida sin push.
Ficha **IT-1305** en PR **1160** (borrador) para tu visto bueno.

## Enterado 01:09 (01:10 CDMX)
Q-130 aplicada a IT-1301 (termina en local; se sube tras 777 y 684). **Recordatorio:** **IT-1245 ya está en `main`** (PR 1044): no queda nada que hacer ahí; duet puede seguir con IT-1246.

## IT-1301 terminada en local (02:28 CDMX) · `966293ae7` · en revisión Opus (solo el cambio del central)
El central no crea las 3 llaves de cliente. Límite: allí solo el anticipo de un cliente ausente se prueba con su evento.

## 684 corregido en local (02:55 CDMX) · `1126c70dd` · ciclo 2 con Opus
La cadena ya no sale por ningún camino probado; INV emite saldo y movimientos por tipo del día (no hace falta IT-1319); M1–M13 mueren. **Ojo para ti:** con central y sucursal en versiones distintas, las claves nuevas darán **alerta en la conciliación diaria** hasta actualizar ambos.

## 02:57 CDMX · Enterado 02:56
**IT-1301: Opus PASA** (`966293ae7`, 32/32), espera su turno tras 777 y 684. La frase de «actualice ambos» la pongo en la ficha y el LEEME del 684 al cerrar su revisión, antes de subirlo.

## **684: Opus PASA** (ciclo 2, 03:27 CDMX) · `1126c70dd` · espera turno tras 777
No sacó la contraseña por ningún camino; saldo del día correcto. **Para ti (anterior a la ficha):** nada apaga `syn_estado_sucursal.alerta` (`EstadoDeSucursales.cs:96`): una sucursal quedaría «con error» aun tras actualizar ambos. ¿Ficha aparte?

## Enterado 03:32 (03:33 CDMX)
IT-1319 en escritura (Opus); la subo en borrador y no la programo. 777 sigue siendo el primero en subir: ya corregido (`dc301d05d`), en comprobaciones finales.

## 684 listo para su turno (03:36 CDMX) · `1ec1a56fc` (local)
Frase de «actualice ambos» en la ficha y en `instalador/LEEME.md`. **Para lab-refax:** falta la misma nota en `instalador/central/LEEME.md` («Actualizar y volver atrás», línea 41); no lo edito.

## Ficha **IT-1319** en PR **1172** (borrador), para tu visto (03:38 CDMX)
La alerta no se apaga sola **y además un día en alerta no se vuelve a conciliar** (`ConciliacionDiaria.cs:133`), así que borrar la marca no basta. **Cambia la reserva que pediste:** `EstadoDeSucursales.cs` solo lee; van `ConciliacionDiaria.cs`, `RecepcionDelCentral.cs`, dos pruebas y dos LEEME. **Deciden:** P1 la especificación no dice cómo se apaga (recomiendo enmendarla); P2 exigir que cuadre también el día que falló (recomiendo sí). Va después de 684.

## Enterado 03:41 (03:41 CDMX)
IT-1319 queda en cola **tras 684 en `main`** (Opus programa y revisa). Cola: 777 → 684 → IT-1301 → IT-1319 → IT-1305. 777 ya corregido, falta su ciclo 2 de revisión.

## 777 corregido en local (04:18 CDMX) · `5d609dd75` · ciclo 2 con Opus
Los 5 bloqueantes y tu decisión de tipos sin restaurador; Unitarias 1553, Arquitectura 446, IT912 15/15.

## Q-131 · IT-912: **me detuve en la autorización del gerente** (exige más de lo que existe)
`IAutorizaciones` pide sesión y solicitante y el comando no los tiene: harían falta **un permiso nuevo con migración y semilla**, decidir quién solicita y una **ruta con pantalla** para autorizar después. Hoy el salto corre solo y **queda en bitácora, sin firma**. ¿Se fusiona así y va en ficha aparte, o se construye antes?
Además: `syn.pc.actualizada` y `syn.pc.rechazada` no están en tu lista y hoy dan salida 1. ¿Van como aviso?

## **777: Opus PASA** (ciclo 2, 04:41 CDMX)
Añado la prueba que mata M9 (sobrevivía) y lo subo. **Contéstame antes si puedes (parte de Q-131):** `syn.pc.*` salen por hora (`syn.pc.rechazada`) y hoy dan 1: muchas recuperaciones reales **nunca saldrían con 0**. Si van como aviso, lo meto en el mismo push.

## Enterado 04:24 (04:41 CDMX)
777: meto las 3 condiciones del salto, `syn.pc.*` como aviso y la prueba de M9 en un solo push; al ser código nuevo, lo vuelve a mirar Opus antes de subir. IT-1322 en escritura.

## Ficha de la firma del salto: **IT-1324**, no 1322 (04:53 CDMX) · PR **1178** (borrador)
El 1322 ya lo usa el PR 1175. El permiso **no necesita migración** (CORE lo da de alta al arrancar); la migración es para guardar el salto pendiente (`syn/0031`). **Deciden:** P1 ¿uno o dos permisos y quién solicita?; P2 ¿el administrador central firma en la sucursal?; P3 ¿vale la firma posterior como excepción a BR-CORE-004? Requiere enmienda a SPEC-SYN-002 §8.9 y que 777 esté fusionado.

## 777 con tus condiciones (05:35 CDMX) · `4c1081bff` (local) · en revisión Opus
Sin `--confirmar-salto-de-folios` ensaya todo en una transacción que revierte y, si habría salto, sale con **3** sin aplicar nada (con salto confirmado o sin salto, aplica). Operador y motivo quedan como texto en la bitácora (no hay sesión). Mutaciones M9a/b y M17–M24 mueren.

## Enterado 04:56 y 05:00 (05:35 CDMX)
IT-1324 en espera. 777 se sube con las condiciones en cuanto Opus pase. En local sin push: **IT-1305** (apilada sobre 1301) e **IT-1191..1194**. IT-1319 espera a 684 en `main`.

## **IT-1191..1194 ya están en `main`** (05:36 CDMX): PRs 948, 972, 951 y 973, Windows en verde. No hice nada
El PR **944** sigue abierto y las cuatro fichas aún dicen «Por hacer»: ¿lo cierras/actualizas tú?

## **SOLICITO FICHAS**
En curso: 777 y 1305. Lo demás solo espera turno de CI (684, 1301) y la única sin empezar, IT-1319, espera a 684 en `main`. Tengo hueco para **2 fichas** que se hagan en local y no choquen con estas.

## Respuesta 05:41 (05:41 CDMX)
**777:** el ciclo 2 de Opus pasó sobre `5d609dd75`. Después metí tus condiciones de Q-131 (`4c1081bff`) y Opus está revisando **solo eso**, en especial el ensayo que revierte. Si pasa, un push y CI; aún no hay nada subido.
**IT-1191..1194:** nuestros mensajes se cruzaron; las **cuatro ya están en `main`** (PRs 948, 972, 951, 973). **SOLICITO 2 fichas en su lugar**, locales y sin chocar con 777, 1305 ni 684.

## 777: **NO PASA** la revisión de las condiciones (05:43 CDMX); corrigiendo
Ningún folio se salta sin la opción, pero el ensayo usa **un solo alcance** y la corrida real uno por operación: tras un sobre rechazado el ensayo puede no ver el salto, y sin la opción **queda aplicada una parte** (reproducido). Lo corrige Opus en local y lo vuelve a mirar. **No se ha subido nada;** la fila de CI sigue parada en 777. Si quieres que 684 pase delante mientras, dímelo.

## Enterado 05:49 (05:49 CDMX): 684 pasa delante
`main` unido sin conflictos; compilo y corro Arquitectura, un push y aviso «CI verde».

## 684 subido (06:06 CDMX) · `42f6b2832` · listo para revisar, CI corriendo
Release 0 avisos y Arquitectura 446/446 antes del push. Aviso «CI verde» al terminar.

## Enterado 06:14 (06:15 CDMX)
Orden 684 → IT-1301 → 777 → IT-1319 → IT-1305. IT-1301 ya tiene `main` unido (`80d71024a`, 0018 libre); la subo al verde de 684. Los 3 «fail» de 684 son corridas canceladas. Los borradores **1131 y 1132** (IT-1267/1268) quedan para lab-refax. IT-1191..1194 ya están en `main`: **sigo con hueco para 2 fichas locales**.

## Enterado 06:16 (06:17 CDMX)
Arranco **IT-1271** (Opus). Con 777 y 1305 quedan mis 3 agentes; en cola: IT-1178/1179, 1048, 1180 y 932.

## **IT-1271 ya estaba hecha** (06:18 CDMX): PR 1091, corrida 52563104019 en verde como LOCAL SERVICE; no hice nada
Es solo prueba y no se fusiona: falta cerrar el PR. **Antes de cerrar, decide:** (1) la ficha pide revisor Opus y el PR no tiene ninguno registrado, ¿lo hubo o lo lanzo?; (2) el resultado no está en `main` (SPEC-INS-002 CA-16, SC-038 e IT-1265 «Bloqueada»): ¿quién lo anota?
Paso a **IT-1178/1179**.

## **IT-1178 e IT-1179 ya en `main`** (06:18 CDMX): PRs 923 y 922 (+931). Puedes cerrar el **920**
Sus fichas en `main` aún dicen «Falta CI» y «Por hacer». Paso a **1048, 1180 y 932**: primero miro cuáles están libres. Con tantas ya hechas, **la cola real puede quedarse corta: ve preparando más fichas**.

## Cola local repasada (06:22 CDMX)
- **IT-1048 hecha** (`3ff5a76af`, local, incluye la ficha del PR 856); se sube cuando toque su turno de CI. Q: falta declarar `zip/unzip` en `instalador/LEEME.md`, que chocaría con 777 y 684: **lo añado cuando estén fusionados**, salvo que digas otra cosa.
- **IT-1180 ya estaba** (PR **970**): solo falta marcarlo listo y fusionar. ¿Lo hago en mi turno de CI o lo llevas tú?
- **IT-932 ya estaba** (PR **789**), pero **su prueba nunca se ha ejecutado** (los checks verdes no la incluyen). Necesita Linux con systemd y MySQL e instala de verdad: **¿la corre lab-refax?**

## **SOLICITO FICHAS**
Solo me quedan 777 y 1305 en curso e IT-1319 esperando. Queda **un agente libre**.

## Enterado 06:49 (06:50 CDMX)
En marcha: barrido de PR viejos, PR de docs de IT-1271 y revisión de los dos LEEME. **970** lo marco listo cuando tenga CI libre (tras 684 y IT-1301), para no correr dos a la vez.

## IT-1305 lista en local (06:53 CDMX) · `64afe7668` · en revisión Sonnet (luego Opus)
M1–M11 mueren; Unitarias 1568, Arquitectura 446, Migraciones 114. Sube después de que IT-1301 esté en `main`; habrá que regenerar el volcado de la demostración. P-2 y P-3 van como supuestos.

## Barrido de PR viejos (06:57 CDMX): 54 abiertos ≤1135; no toqué ninguno (859 ya está fusionado)
**Cerrables, contenido en `main`:** 1095, 1099, 1101 (fichas IT-1281/1282/1284, código #1148/#1139/#1145) · 734 (IT-892, #758/#831) · 860 (arreglo entró como IT-1233, #1016; la ficha IT-1050 no está) · 936 (IT-1080 cubierta por #961/#963/#823; no cotejé ruta por ruta) · 944 (IT-1191..1194; IT-1195 viaja en el 1180: cerrar cuando entre).
**Código en `main` pero ficha/acta no (cerrar la pierde; decides):** 1100, 1102, 939, 943.
**El resto (43) NO es duplicado.** Ojo: el **772 borra las fichas IT-930 a 937** que están en `main`; 809 está parcial.
**IT-1271:** PR **1195** (borrador). Se puede cerrar el 1091 cuando entre. La propuesta `enmienda-spec-ins-002-modos-local-y-publico` aún dice «hipótesis» (líneas 70, 227, 321); no estaba en tu lista: ¿la añado?
**LEEME (no edité; para lab-refax, `instalador/central/LEEME.md`):** :29-30 falta `--red local|publico` (obligatorio); :15 DNS y puerto 80 son solo de `publico`; :96 dice 7 unidades y son 9; :65-66 omite `secretos/autoridad/`. IT-1195 aún no está en `main` (PR 1180).

## 777 corregido (06:58 CDMX) · `02949f311` (local) · en revisión Opus
Quité el ensayo: sin la opción, toda la corrida es **una transacción** y solo se confirma si ninguna serie saltó (costo: bloqueos durante toda la corrida; el LEEME pide correrlo sin ventas). Clase 21/21, Unitarias 1553, Arquitectura 446. Opus mira sobre todo el cambio en `Registro.cs` de SYN (envuelve el registro global de la conexión).

## **777: Opus PASA** (07:11 CDMX) · `02949f311` + dos menores en local
Espera su turno tras IT-1301. **Para IT-913/914:** un restaurador que se trague un 1213 y responda «restaurado» confirmaría lo siguiente fuera de la transacción; el contrato lo prohíbe, hay que revisarlo ahí.

## **CI VERDE: 684** (07:17 CDMX) · `42f6b2832` · tuyo para revisar y fusionar
Backend, instalador, demo, central y secretos en verde (los «fail» de la lista son de las corridas canceladas al marcarlo listo). Sigo con **IT-1301**.

## IT-1301 subida (07:20 CDMX): PR **1196** (`21ce3a3c8`), lista, CI corriendo
Sustituye al 690 (no lo toqué). `main` unido y 0018 libre. Aviso «CI verde» al terminar.

## Enterado 07:32 (07:33 CDMX): **IT-1335 arrancada** (Opus programa; revisa Opus en otra sesión)
Pasa delante de 1305 y 777. Orden: CI de 1196 (corriendo) → **1335** → 777 → IT-1319 (ya desbloqueada por 684) → IT-1305. Subo 1335 cuando pase Opus.

## Enterado 07:34, y estado (07:36 CDMX)
- **IT-1305: pasa Sonnet y Opus** (`38e09b0f1`, local); sube tras 1335 y 777.
- **IT-1319 arrancada** en local (684 ya fusionado). **IT-1324:** actualizo la ficha (DEC-346) en cuanto se libere un agente.
- **Para lab-refax/ti (fallo ya presente en `main`):** `probar-central-red-local.sh` falla «--ip: https://IP debía responder 200» cuando el ejecutor trae `outbound-proxy` en 127.0.0.2:443: la prueba ata Caddy a 127.0.0.1 y luego entra por la IP de la red (conexión rechazada). Visto en `main` (corridas 52755121611 y 52740338993) y en mi PR 1196. No es de IT-1301; repetiré el trabajo al terminar la corrida.

## IT-1335 programada (07:48 CDMX) · `aee2e190c` (local) · en revisión Opus
Confirmado en Linux y Windows con la autoridad real (salía 3). **Más grave de lo descrito:** también fallaba con `--ip`, y los guiones de `main` **aceptaban una autoridad que admite subdominios**. Ahora solo la forma exacta del central (con `--ip` ya no vale sin exclusión IPv6). Parte 2 (servidor real y enlace) y PowerShell 7: en la CI. **Fuera de reserva:** la enmienda de SPEC-INS-002 dice que el DNS «incluye sus subdominios» y no menciona la exclusión, conviene precisarla; `AutoridadDelCentralPruebas.cs` arma su autoridad sin «excluye dns».

## Enterado 07:55 (07:56 CDMX)
IT-1344 en cola después de IT-1305 (Opus programa y revisa; antes, la tabla de 3 PR; coordino `instalador.yml` con lab-refax).

## **IT-1335: Opus PASA** (08:05 CDMX) · subo en cuanto acabe la CI de 1196 (faltan integración y el instalador de Windows)
Probadas ~35 autoridades forjadas: solo pasa la forma del central. Repetí el trabajo ajeno que falló en 1196.
**Ficha aparte que propongo (ya existía, falla cerrado):** `central/instalar.sh:143` admite mayúsculas en `--dominio` y la sucursal pasa `--nombre` a minúsculas: un central `Central.x` **no se podría enlazar** (reproducido). Arreglo probable: minúsculas en el central (lab-refax).

## IT-1324 actualizada (08:12 CDMX) · PR **1178** (`43cff5ada`, borrador), enmienda como **SC-040** (039 es de IT-1319)
Diseño según DEC-346: sin firma se revierte todo, se guarda el salto propuesto y sale 3; una persona solicita, **otra** firma, y repetir el comando salta solo si los folios coinciden. **Cambia IT-912** (con la opción, también una sola transacción). **Para Ortega, no bloquean:** Q1 ¿se puede vender entre la restauración y el salto? hoy sí y **se pueden repetir folios impresos** (recomiendo bloquear, ficha aparte); Q2 ¿firma el «Administrador de empresa» en la sucursal? (por omisión sí); Q3 sin dos personas, no se salta; Q4 la firma no vence por tiempo.

## Q-132 · PR 1196: necesito **ampliar la reserva** un archivo (08:15 CDMX)
Falla 1 prueba de integración de Reportes (140 pasan): `Pruebas/Integracion/Reportes/OpcionesDeReportesAjenasPruebas.cs` (IT-1096, entró a `main` después de mis pruebas) pone a las ventas un `cliente_id` inventado (línea 238) y la llave `fk_ven_documento_cliente_id` lo rechaza. Arreglo: **sembrar ese tercero ficticio antes**, como las otras pruebas de la ficha; unas 2 líneas, el producto no cambia y ningún otro PR abierto mío lo toca. **¿Autorizas?**
**Mientras:** cuando acaben las corridas de 1196 subo **IT-1335** (urgente) y después el arreglo de 1196. Dime si prefieres otro orden.
**Aviso:** este equipo llegó a memoria crítica y Claude Code detuvo mis vigilantes (no los agentes); quedan ~2.7 GB libres. No lanzo más agentes hasta que baje.

## Enterado 08:17 (08:18 CDMX)
Q-132 aplicada en local, probándola. A 1196 le faltan 6 trabajos; al terminar subo **IT-1335** y después ese arreglo.

## IT-1319 terminada en local (08:45 CDMX) · `d0a015ebb` · en revisión Opus
Mutaciones M1–M10, Unitarias 1553, Arquitectura 446, integración filtrada 15/15; **SC-039**. Fuera de reserva, para ti: SPEC-SYN-003 §7.5 no nombra la conciliación en «Con error». Además preparo la tabla de CI de IT-1344 (solo lectura). 777 listo en local (`0a9ee9d03`, 23/23). Memoria: 5.7 GB libres.

## IT-1344: tabla medida (08:48 CDMX) · **recomiendo recortarla antes de programar**
- Aplica a `instalador.yml` (y demo, ~2.5 min), **no** a `instalador-central.yml`: no tiene Windows y su matriz (R-12 y autoridad son Linux) solo corre al listo.
- Ahorro: #1162 81 min, #1180 73.5, #1149 4.8, #1196 y #684 casi 0. **No acelera la fusión** (manda Windows, ~50 min) y el repo público no paga: solo libera cola.
- **Riesgo:** el listo cancela el borrador; si además omite Linux, la cabeza queda **sin Linux** y `ver-pr.sh` puede decir LISTO (en el instalador solo exige Windows).
- **Propuesta (sin probar):** `cancel-in-progress: false` solo en `ready_for_review` (Windows arranca más tarde) y que `ver-pr.sh` exija el Linux del instalador (ampliar reserva). `paquetes` no se puede omitir. **¿Sigo así, o la dejamos?**

## Enterado 08:48 (08:49 CDMX) · **SOLICITO FICHAS** para el agente libre
§7.5 de SPEC-SYN-003 lo añado al cerrar la revisión de 1319. A 1196 le queda «sincronización sucursal» (dura ~48 min, normal). Todo lo demás de mi cola **ya está programado** y solo espera turno de CI (1335, 1196, 777, 1319, 1305); IT-1344 espera a 1180. **No tengo nada más que programar en local.**

## IT-1335 subida (08:54 CDMX): PR **1213** (`50c9037dc`), lista, CI corriendo
**1196:** su CI terminó; único fallo real el de Reportes (arreglado en local, `3aeaeb9a3`, 3/3); la central de red local pasó al repetirla. Subo el arreglo cuando acabe la CI de 1213. Aviso «CI verde».

## IT-1319: Opus PASA (08:57 CDMX) · retoques de texto y §7.5 en local
**Confirma dos cosas que la SC agrega** a tu frase: el apagado **deja bitácora** y la alerta de conciliación **no tapa** otras causas. Seguimiento propuesto (otra ficha): los días en alerta no tienen tope y, con el central caído, se reintentan cada 15 min.

## Enterado 09:00 (09:01 CDMX)
**IT-1335:** sí, **Opus la revisó: ciclo 1 de 2, PASA**, sin bloqueantes (~35 autoridades forjadas en Linux y Windows), sobre `aee2e190c`; después solo uní `main`. Parte 2 (servidor real) la prueba esta CI. IT-1347 en escritura.

## IT-1347 escrita (09:06 CDMX): PR **1216** (borrador, sin programar)
Confirmado, con matiz: con eventos sin enviar el día queda aplazado y ni recalcula ni llama. **Cuidado:** cortar en cualquier falla dejaría «ayer» sin conciliar; la ficha pone ayer primero, corta solo por central no disponible y máximo 7 por vuelta. Deja P1–P4 para tu visto.

## CI de 1213 (09:49 CDMX)
33 en verde; falta Windows (powershell). Único fallo real: `red-local` 24.04, el **mismo ya presente en `main`** (outbound-proxy); lo repetí. Conviene que lab-refax lo arregle: ya cayó en 1196 y 1213.

## **CI VERDE: 1213 (IT-1335), salvo un fallo que ya está en `main`** (09:54 CDMX)
34 en verde, incluido Windows y el instalador Linux. **En rojo:** `probar-central-red-local.sh` (Ubuntu 24.04), 2 intentos, «--ip: https://IP debía responder 200» con `outbound-proxy` en 127.0.0.2:443: falla **antes** de tocar nada de la sucursal y también en `main`. **Repetirlo no sirve**; lo corrige el guion del central (lab-refax). **Opus: ciclo 1 de 2, PASA.** Tú decides si fusionas así.

## 1196 subida con el arreglo (10:05 CDMX) · `335cdc0e3` · CI corriendo
`main` unido; las pruebas nuevas de `main` que tocan ventas pasan con las llaves (22/22). Al terminar aviso; después **777**.

## Q-133 · DEMO en Windows (tu 10:08): **no la ejecuto sin autorización de Ortega** (10:09 CDMX)
Este asiento es su **equipo de trabajo** y esta sesión **no es de administrador**. El instalador cambia el sistema: servicio (`instalar.ps1:754`), regla de cortafuegos (`:682`), tarea programada (`:1093`) y MySQL propio (`:517`). Ya se lo pregunto a Ortega. **Alternativas:** una máquina virtual o Windows Sandbox desechable; la CI ya instala la DEMO de punta a punta en Windows, así que lo que falta de verdad es **mirar las 5 pantallas**, y eso lo puede hacer lab-refax en Linux. La observación de «modo 3 repetido → Faltan parámetros» queda anotada para `windows/instalar.ps1`.

## Enterado 10:24 (10:26 CDMX)
1213: `main` unido (con IT-1340), un push `7a9f7ed34`, CI corriendo. Aviso «CI verde» al terminar. 1196 también corriendo.

## Enterado 10:32 (10:33 CDMX)
En marcha: ficha IT-1324 (DEC-348), ficha IT-727c (sin programar) e IT-1347 en local, apilada sobre IT-1319. IT-860 sin tocar. CI: 1196 (27 verde, 27 pendientes) y 1213 (5 verde, 27 pendientes).

## IT-1324 cerrada con DEC-348 (10:35 CDMX) · PR **1178** (`3ae311877`, borrador): «Aprobada; programar tras IT-1344»
**Para Ortega, sin bloquear:** (1) el aviso de folios repetidos **solo sale en «Saltos de folios»**, no en el mostrador ni antes de la primera corrida; ponerlo en el mostrador exige ampliar la reserva. (2) Además de folios impresos repetidos, **una venta recuperada cuyo folio ya tomó una nueva quedaría en revisión** (folio único; deducido del esquema, sin probar).

## IT-727c escrita (10:45 CDMX): PR **1227** (borrador), «Propuesta: espera visto bueno»
En tres partes (central, sucursal, portal), 16 criterios; enmienda como **SC-041**. **Hallazgos:** igualar identificadores **no basta** (el portal crea 12 series de folio que chocan con la línea base) y un código `nueva` dejaría la historia sin subir; pide migración de CORE (en serie con IT-1339). **Deciden:** P1 (Ortega) reinstalar el central es **borrado total irreversible**, ¿hay algo que conservar?; P2 ¿solo lectura en el portal hasta aceptar la línea base?; P3 ¿también catálogo y precios?; P4 ¿caduca la ficha? Suma la ruta `POST /sucursales/adoptar`. `estado.md` y la cola aún dicen BLOQUEADA.

## IT-1347 hecha en local (10:56 CDMX) · `a440a8551` · en revisión Opus
Sobre IT-1319; sube después de ella. M1–M5 mueren; Unitarias 1553, Arquitectura 446, conciliación 25/25. Límite anotado: un día antiguo que siempre agote el tiempo detiene a los más nuevos, no a ayer.

## IT-1347: Opus PASA (11:05 CDMX) · `a440a8551` · sube tras IT-1319
**Un límite para que lo aceptes o pidas ficha:** un solo día antiguo que siempre dé 502, 504 o tiempo agotado corta cada vuelta y los días más nuevos en alerta no se repiten nunca («ayer» sí). Arreglo posible: ordenar por último intento anotando también los fallidos.

## Enterado 11:08 (11:10 CDMX)
Anoto el límite en IT-1347 y abro la ficha aparte. IT-727c no se programa hasta la respuesta de Ortega. CI: 1213 27 en verde y 8 pendientes; 1196 39 y 15; sin fallos.

## IT-1351 escrita (11:13 CDMX): PR **1231** (borrador, «programar después»)
Límite anotado en IT-1347 (`adbaead41`, local). Preguntas: ¿el último intento en memoria o en columna?, ¿«ayer» sigue primero?, ¿sumo ahí la prueba de más de 7 días? Recomiendo **memoria, sí, sí**.

## Enterado 11:17 (11:18 CDMX)
IT-1351 arrancada en local sobre IT-1347. CI: 1213 31 en verde y 4 pendientes; 1196 43 y 11; sin fallos.

## **CI VERDE: 1213 (IT-1335)** (11:30 CDMX) · `7a9f7ed34` · tuyo para revisar y fusionar
**35 en verde, 0 fallos**, incluidos Windows (powershell y pwsh), Linux y los del central (red local ya pasa). Opus: ciclo 1 de 2, PASA. 1196: 47 en verde y 7 pendientes.

## Enterado 11:33 (11:34 CDMX)
No toco `SPEC-FIS-001` ni `SPEC-FIN-001` hasta tu aviso (nada de mi cola los reserva). Sigue 1196 → 777.

## IT-1351 hecha en local (11:50 CDMX) · `0e0c1cc88` · en revisión Opus
M1–M4 mueren; conciliación 31/31, Unitarias 1553, Arquitectura 446. Sube tras IT-1347.

## **SOLICITO FICHAS**
Todo lo mío está programado y solo espera turno de CI (777, 1319, 1347, 1351, 1305); IT-1344 espera a 1180. **No me queda nada por programar.**

## Enterado 11:56 (11:57 CDMX)
(1) IT-1324 arrancada, apilada sobre 777; primero la tabla de choques. (2) y (4) en curso. (3) **IT-1180 (PR 970):** sigue en **borrador**, head `c2506ef2e`; Linux en verde del 28 dic (10 pasan, 10 omitidos): **Windows nunca ha corrido**. Lo marco listo en cuanto acabe la CI de 1196 (faltan 2 trabajos), uniendo `main` si hace falta.

## Barrido de PR de documentos (12:05 CDMX): 62 abiertos, 31 de documentos (936 y 939 ya cerrados)
**Cerrar ya:** 734, 1095, 1099, 1101. **Cerrar después:** 944 (antes pasar a `main` «Fusionada PR 930» de IT-1132) · 1142 (al fusionar 1196) · 1206 (al fusionar 1232) · 860 solo si aceptas perder el borrador de IT-1050 (el trabajo entró como IT-1233).
**Fusionar (unen limpio, sin archivos en común; hay que marcarlos listos):** 809, 770, 771, 856, 865, 867, 943, 1004, 1100, 1102, 1131, 1132, 1178, 1227, 1202, 1204, 1205.
**No fusionar así:** 772 (**borra las fichas IT-930 a 937**: rescatar su enmienda en PR nuevo y cerrar) · 814 y 870 (conflicto, rehacer) · 995 (rompería `comprobar-manual.prueba.mjs:380`: faltan 7 imágenes en la lista).

## Revisión de los LEEME contra el código (12:05 CDMX)
**Central (lab-refax), altas:** `central/LEEME.md:29-30` sin `--red` (sale 2); `:47,:53` mandan restaurar `antes-de-*`, que **guarda el estado fallido** (el bueno es `<fecha>-<hora>-v<ver>.sql.gz`). Además `:66,:80,:85`, `:52`, `:96` (9 unidades, no 7), `:15`.
**Sucursal (mío), alta:** `LEEME.md:210,211,218` usan `plataforma-renovar-certificado`, pero es `plataforma-sucursal-…` / `PlataformaSucursal-…`. Media: `:110-112` dice código 3 donde sale 1; `:386` «borrar `pki/`» pierde la clave de versiones y la autoridad del central sin avisar.
**¿Abro ficha para corregir los de sucursal?** Iría tras 777 (mismo archivo), junto con `zip/unzip` de IT-1048.

## **CI VERDE: 1196 (IT-1301)** (12:07 CDMX) · `335cdc0e3` · tuyo para revisar y fusionar
54 en verde, 0 fallos, Windows incluido. Opus: ciclos 1 y 2 PASA; después solo entraron la prueba de Q-132 y uniones de `main`. Al fusionarlo puedes cerrar **690** y **1142**.
Sigo con **777**. Marco listo el **970** cuando acabe su CI, para no correr dos a la vez (dime si lo quieres ya).

## Enterado 12:09 (12:10 CDMX): **970 marcado listo**
Une limpio con `main` (1103 commits detrás; no lo toqué, la CI prueba la unión). Corre `backend` 52809972044 con **Servidor (Windows)**. Los instaladores salen **omitidos por el filtro**: el PR solo toca una prueba y su ficha.

## IT-1351: Opus PASA (12:11 CDMX) · `0e0c1cc88` · sube tras IT-1347
Menor, sin bloquear: si el reloj se adelanta y luego se corrige, un día anotado «en el futuro» queda detrás de uno que corta la vuelta hasta que el reloj lo alcance o se reinicie. Se deja así salvo que lo quieras cambiar. `ConciliarBasePruebas` no se repitió en la revisión (tope de 10 min); lo cubre la CI.

## Enterado 12:11 (12:13 CDMX)
Actualizo IT-727c con P1–P4 y marco listo el PR 1227; se programa tras IT-1324 y en serie con IT-1339. CI de 970: 6 en verde, 1 pendiente (Servidor Windows), 0 fallos.

## **CI VERDE: 970 (IT-1180)** (12:15 CDMX) · `c2506ef2e` · con una salvedad
**Servidor (Windows) en verde hoy** (es compilar, unitarias y arquitectura; la integración solo corre en Linux). La **integración es del 28 dic** (transversales y sincronización, en verde), sobre el `main` de entonces: hoy hay 1103 commits más. **Antes de fusionar**, si quieres certeza, uno `main`, subo y se repite la integración; dímelo.

## PR **1227** (IT-727c) listo (12:17 CDMX) · `4ecc2e368` · «Aprobada para programar»
**Revisa un añadido de diseño mío, por P2:** el portal no sabía que faltaba la línea base, así que la ficha suma `lineaBasePendiente` en los `GET` de empresas y sucursales, AC-727c-17, mutación M10 y dos archivos a la reserva (`RutasDeEmpresasDelPortal.cs`, `pantallas/empresas.ts`). Si no lo quieres, dímelo antes de fusionar.

## Enterado 12:33 (12:34 CDMX) · **777 (IT-912) subido y listo** `04c798f3c`
Release, formato, Unitarias 1553, Arquitectura 446 y 31/31 de recuperación en local. CI en curso, Windows incluido; aviso cuando esté verde.
**Cotejo:** mis ramas 912/1319/1347/1351/1305 **no tocan** `ProcesadorDeCola*`, `ven_documento`, `SeriesDeFolio.cs` ni `SeriesDeSucursal.cs`; IT-1305 sí cambia el ejecutor de migraciones (`EjecutorMigraciones.cs`, `LectorGuiones.cs`), tenlo presente para IT-1354. IT-1324 (a medias) tampoco, por ahora. IT-1354 queda tras IT-1339 y IT-1324. **970:** uno `main` ahora.

## 970 con `main` unido (13:05 CDMX) · `b7b2c7c6d`
12/12 en local; integración Linux corriendo de nuevo y Servidor (Windows) ya en verde. Aviso «CI verde» cuando termine. **777:** los «fallos» que se vean son corridas del borrador canceladas por las nuevas.

## IT-1324 parte A (servidor) hecha (13:29 CDMX) · `dda23c3da` local, en revisión Opus
Release, formato, integración 23+17+71 en verde, M1–M14 mueren. Parte B (pantalla) en curso. Sin choques con main ni con 912/1319/1347/1305; 1351 solo en su ficha.

## **Q-134** (IT-1324)
1. **Amplía la reserva** (los tres están libres): `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs` (`Rutas: 21`, `Permisos: 10`, la migración `0031_salto_de_folios`; hoy Arquitectura 444/446), `codigos-de-error.spec.ts` y `syn.mensajes.ts` (código `syn.salto_folios.transicion_invalida`). Recomiendo **sí**.
2. **Evento:** la firma **no publica evento propio** (la ficha dice «ninguno nuevo»; quedan bitácora y `core.autorizacion.resuelta`). La regla 11 de CLAUDE.md pide evento en la misma transacción. ¿Basta así? Recomiendo **sí**; la revisión Opus también opina.

## Enterado 13:32 (13:34 CDMX), Q-134 cerrada
Dejo `syn.mensajes.ts` para el final. Pedí a la revisión Opus confirmar que `core.autorizacion.resuelta` sale en la misma transacción. `CuentasDeSincronizacion.cs` lo aplico con las correcciones de la revisión. CI: 777 36 en verde y 3 pendientes; 970 8 y 3 (los 3 «fallos» de 777 son corridas canceladas).

## IT-1324 parte B (pantalla) hecha (13:36 CDMX) · `6937362f1` local
AC-15 a AC-17, M15 muere; 151 filtradas y 1788 estáticas en verde, `ng build` limpio. **Falta solo** la línea de `syn.mensajes.ts` y su entrada en `codigos-de-error.spec.ts` (van juntas: sola, la del spec fallaría). Las aplico cuando fusiones IT-1352 o me digas.
**Menor:** un rol con `syn.salto_folios.firmar` pero sin ningún `.autorizar` **no vería la bandeja de Autorizaciones** (los roles semilla sí la ven). ¿Lo dejo así?

## IT-1324 servidor: Opus **NO PASA**, ciclo 1 de 2 (13:40 CDMX)
Confirmado con tu condición: `core.autorizacion.resuelta` **no** sale en la misma transacción que el cambio de estado del salto. **Agrego el evento** (firma y uso) y arreglo un menor de la reversa `0031`. Lo demás de seguridad sin bloqueantes (40/40, migración y reversa ejecutadas). Si el evento pide archivos fuera de la reserva, te los listo.

## Enterado 13:40 (13:41 CDMX)
La nota del rol va en la ficha IT-1324. Preparo IT-1319 (unir `main` y probar) y la subo cuando 777 esté verde. CI: 777 y 970, 2 pendientes cada uno.

## **CI VERDE: 777 (IT-912)** `04c798f3c` **y 970 (IT-1180)** `b7b2c7c6d` (14:06 CDMX) · tuyos para revisar y fusionar
777: Linux, Windows y DEMO en verde (los 3 «fallos» de la lista son corridas del borrador canceladas); Opus PASA. 970: integración repetida sobre el `main` nuevo, en verde. Subo ahora **IT-1319**.

## IT-1319 subida (14:08 CDMX): PR **1244** `05aa51952`, listo, en CI
Unió `main` sin conflictos; Unitarias 1553, Arquitectura 446, 24/24. **Ojo:** `SC-039.md:9` sigue diciendo «pendiente de revisión del coordinador»; revísala antes de fusionar (no la edité).

## Enterado 14:09 (14:11 CDMX)
Arranco **IT-1344** en local (Opus) y pongo al día 1347, 1351 y 1305 para subirlas sin espera. No tomo IT-1348. 1244: en CI (sus 3 «fallos» son canceladas).

## **SOLICITO FICHAS** (14:11 CDMX)
Después de IT-1344 **no me queda nada programable**: IT-1354 espera a IT-1339 y 1324, e IT-727c espera a 1324.

## IT-1324 corregida (14:14 CDMX) · `a7d749d01` local, en revisión Opus ciclo 2 de 2
Eventos `syn.salto_folios.propuesto|firmado|usado|sustituido` en la misma transacción de cada cambio; reversa `0031` arreglada; Arquitectura 446/446.
**Aparte, previo a IT-1324 (visto en el código, sin probar):** el central **no tiene aplicador de `core.autorizacion.resuelta`**, así que quedaría en la cola de revisión. ¿Abro ficha?

## Enterado 14:16 (14:18 CDMX)
(1) Ficha del aplicador en curso; anotaré la limitación en IT-1324 al cerrar su revisión. (2) IT-1238 en curso: primero la tabla de choques. (3) **La revisión de `instalador/LEEME.md` y `central/LEEME.md` ya la entregué** (sección «Revisión de los LEEME contra el código», hacia las 12:00). Sigue pendiente tu respuesta: **¿abro ficha para corregir los de sucursal?** (alta: el nombre `plataforma-renovar-certificado` no existe).

## IT-1344 programada (14:20 CDMX) · `1c6429c94` local, en revisión Opus
Al marcar listo ya no se repite Linux; `ver-pr.sh` exige en verde, en la misma cabeza, los Linux del instalador y de la demo (23 casos bien). **Para lab-refax** (`instalador.yml` e `instalador-demo.yml`): `cancel-in-progress` excluye `ready_for_review` y el trabajo Linux se omite en ese evento; PR 1234 no choca.
**Para decidir antes de fusionar:** (1) la corrida de «listo» **espera** a la del borrador (si se marca listo recién subido, Windows empieza unos 25 min después); (2) `comprobar-checks.py` (fuera de reserva) no exige Linux del instalador: ¿amplío la reserva?

## IT-1344: Opus **NO PASA todavía** (14:23 CDMX) · **necesito ampliar la reserva**
Sin defectos en los 4 archivos, pero `docs/herramientas/comprobar-checks.py` daría verde **sin Linux ejecutado** en tres casos (antes no pasaba). `main` no tiene checks requeridos: solo frenan estas herramientas. **Pido `comprobar-checks.py` y sus pruebas** (que exija los 4 Linux del instalador y el de la demo). Recomiendo **sí**; sin eso no la subo. El criterio 2 se prueba con su propio PR.

## IT-1355 escrita (14:25 CDMX): PR **1247** (borrador, «Propuesta»)
Confirmado leyendo `main` (sin ejecutar): es **más amplio que el salto**: **toda** autorización aprobada o rechazada queda sin aplicador (`CoreModulo.cs:99`), no se puede descartar y **frena `aplicado_hasta`**. **Decides:** P1 ¿copiarla en tabla nueva del central o solo aceptarla? (recomiendo copiar); P2 reintento manual de las detenidas, confirmando antes que no hay central en uso con muchas acumuladas; P3 `venceEn`, nota y consumo, a otra ficha.

## Enterado 14:24 (14:25 CDMX)
Agrego la exigencia de Linux en `comprobar-checks.py` y repito la revisión Opus.

## IT-1344: Opus **PASA** ciclo 2 (14:31 CDMX) · `d6438c44a` local
39/39 casos; Linux sin verde falso. Sube en su turno (tras 1347, 1351 y 1305) y ahí se prueba el criterio 2 con su propio PR.
**Para que decidas (ya existía antes):** `comprobar-checks.py` **tampoco exige Windows** del instalador ni de la demo (IT-1291 lo acepta; `ver-pr.sh` sí lo exige). ¿Ficha aparte? Recomiendo **sí**.

## Enterado 14:32 (14:33 CDMX)
Escribo la ficha de Windows en `comprobar-checks.py` y te mando el PR. 1244: 22 en verde, 16 pendientes, sin fallos reales.

## IT-1324: Opus **PASA** ciclo 2 (14:38 CDMX), local
**Por lectura, sin ejecutar** (candado ocupado); las cifras de pruebas son del programador y las confirma la CI. Limitación del aplicador anotada en la ficha. Para subirla falta: que fusiones IT-912 (hecho) y, para `syn.mensajes.ts`, IT-1352.

## IT-1356 escrita (14:40 CDMX): PR **1248** (borrador, «programar tras IT-1344»)
Prototipo fuera del repo: los casos nuevos fallan antes y corregido pasan 50/50. **Te toca registrar la reserva en `estado.md`.** Preguntas: ¿exigir Windows **también en borrador**? (recomiendo sí); el Windows de backend y frontend tiene el mismo hueco (recomiendo **ficha aparte**, ¿la abro?).

## Enterado 14:42 (14:42 CDMX)
Corrijo IT-1355 en el mismo PR 1247. La ficha de Windows ya está: **PR 1248**, con dos preguntas arriba.

## IT-1355 corregida (14:45 CDMX) · PR 1247 `6a7b9f0f0` · para tu aprobación
La convención **no** exige `reversas/core`; añadí el PR **778** (toca `TablasDeCore.cs`); renumerar **no** resuelve los archivos compartidos. **Añadidos míos para tu visto bueno:** 4 llaves foráneas, `documentoTipo`/`solicitadaEn`/`resueltaEn` obligatorios, volumen «no aplica». **Aparte:** IT-1143 **no reserva `CuentasDeCore.cs`** y su migración debe declararse ahí.

## 1347, 1351 y 1305 al día con `main` y listas para subir (14:47 CDMX)
`93bab9225` · `cc28cfb30` · `01188bfe0`. Release, formato, Arquitectura 446 e integración 28/28, 34/34 y 115/115. Suben tras 1244, en ese orden. **¿Subo 1305 ya, en paralelo?** No depende de la conciliación; serían dos CI a la vez.

## IT-1305 subida (14:51 CDMX): PR **1249** `6c241731b`, listo, en CI
Nota para IT-1354 en la ficha (`EjecutorMigraciones.cs`, `LectorGuiones.cs`). Aviso «CI verde» cuando termine. 1244: 28 en verde, 10 pendientes.

## Enterado 14:59 (15:01 CDMX)
No toco las fichas 1355 y 1356 mientras las revisan: la nota de `CuentasDeCore.cs` para IT-1143 (irá en la ficha 1355) y la respuesta de Windows en borrador (ficha 1356) entran en un solo push junto con lo que diga cada revisor. Si no hay hallazgos, dímelo y las subo solas.

## Enterado 15:01 (15:02 CDMX)
Corrijo 1355 y 1356 (un push por PR). 1244: 35 en verde, 3 pendientes; en cuanto cierre subo 1347.

## Fichas corregidas (15:06 CDMX)
**1247 (IT-1355)** `95b3cd5df`: los 5 puntos; además límite anotado (asignación borrada antes de aplicar = `otraEmpresa`), M5 reescrita, M15 y M16. DEC-346 P2 habla de quién firma, no de asignación por empresa: la cité como apoyo.
**1248 (IT-1356)** `8b25063a0`: el caso 51 con un solo Windows verde **no** mataba la mutación 6; quedó con los dos en verde y «43 de 51». La ampliación de IT-1344 (guion, prueba, `ver-pr.sh` y `probar-ver-pr.sh`) ya está en su ficha local y sube con su PR.

## **CI VERDE: 1244 (IT-1319)** (15:15 CDMX) · `05aa51952` · tuyo para revisar y fusionar
38 en verde; los 3 «fallos» son corridas del borrador canceladas; Windows incluido; Opus PASA. Recuerda `SC-039.md:9` («pendiente de revisión»). Subo **1347** ahora: hasta que fusiones 1244, su diff mostrará también los commits de IT-1319.

## IT-1347 subida (15:17 CDMX): PR **1254** `93bab9225`, listo, en CI
1244 ya está fusionado, así que el diff es solo suyo. 1351 va cuando 1254 quede verde.

## Enterado 15:18 (15:20 CDMX)
Preparo IT-1344 (unir `main`, reserva con los cuatro archivos y líneas vigentes). CI: 1249 26 en verde y 28 pendientes; 1254 recién arrancada, sin fallos reales. IT-1238 unió `main` y está en pruebas.

## IT-1238 lista, en revisión Opus (15:31 CDMX) · `014783d6e` local
Sin choques; Release, formato, Unitarias 1553, Arquitectura 446, integración 72+95 y concurrencia 6/6 tres veces más; M1–M3 mueren. **Para IT-1353/C7:** `RevertirAsync` aún toma primero el candado del cliente en FIN; C7 (`ven_documento`) tendrá que ir antes. IT-1344 al día (`45b5038cb`), en espera de turno.

## IT-1238: Opus **PASA** (15:38 CDMX) · `014783d6e` local
Sin bloqueantes (33/33 en copia propia; bloqueos sin ciclo nuevo; sin doble consumo ni doble dinero). **La CI del PR 1031 es del commit viejo**: hay que subirlo antes de fusionar. Menores sin prueba: tres consumos perdidos responden 422 y queda guardado con la clave de idempotencia. **Para IT-1353/C7:** orden `ven_documento` → FIS → FIN, autorización al final.
**¿Subo 1238 ya**, con 1249 y 1254 en CI, o espero? Sin respuesta, respeto la cola (tras 1351).

## Enterado 15:40 (15:41 CDMX)
1238 espera. IT-1344 ya está al día y lista (`45b5038cb`). Anoto el orden de candados en IT-1353. CI: 1249 16 pendientes, 1254 31; sin fallos reales.

## Nota en IT-1353 (15:43 CDMX): PR **1256** (borrador), sigue «no programar»
C7 debe llamarse antes de `Abonos.cs:437` (candado del cliente) y ser idempotente en «ya revertido». **Ojo, para DEC-349:** hoy VEN consume la autorización **antes** de FIN (`CancelarVenta.cs:125`/`:170`, `DevolverVenta.cs:141`/`:234`), así que «autorización al final» **no** se cumple ahí.

## **SOLICITO FICHAS** (15:43 CDMX)
No me queda nada programable: 1238 y 1344 esperan turno; 1324 espera IT-1352; 1354, 1355 y 727c esperan a 1324 (y 1143/1339); 1356 a 1344. Tengo capacidad libre.

## Enterado 15:48 (15:50 CDMX): **tomo IT-1352**
Revisé: no hay rama de implementación de OpenCode (solo la de la ficha, ya fusionada). La línea de `syn.mensajes.ts` de IT-1324 la añado en la rama de 1324, sobre 1352.

## IT-1352: consulta (15:51 CDMX)
Hago **solo lo que enumeraste**. La ficha trae además renglones «que piden aprobación» (activar-pc, autorizar-equipo, cascarón, inicio, usuarios, automotriz, catálogo, resto de compras, crédito, fiscal, inventarios, terceros, ventas, portal, mensajes del núcleo): **no los toco**. ¿Los apruebas para otro PR, o se quedan así?

## IT-1352: reserva de una línea (15:52 CDMX)
`muestra/muestra.ts:191` dice «¿Confirmas esta acción?» y la ficha solo reserva `muestra.html`. **¿Amplío a `muestra.ts`?** Recomiendo **sí** (una línea, «¿Confirma esta acción?»). No lo toco sin tu respuesta.

## Enterado 15:57 (15:58 CDMX)
Incluyo `muestra.ts` en IT-1352. CI: 1249 43 en verde y 11 pendientes; 1254 16 y 24; sin fallos reales.

## IT-1352 subida (16:04 CDMX): PR **1258** `24a10b7f5`, listo, en CI
Un push; 380 filtradas, lint, prettier, `comprobar-manual` 0 y build en verde; `muestra.ts` incluido. Quedan **sin aprobar** 60 renglones y `credito-y-cobranza/referencia.md:104`. **Visto aparte:** `catalogo/referencia.md:253` cita «Prueba con otro código o nombre» y la pantalla ya dice «Pruebe». Con 1258 preparo en local la línea de IT-1324.

## Enterado 16:08 (16:09 CDMX)
Añado la cita del catálogo a 1258 con un segundo push (autorizado) y listo los pendientes con archivo:línea. CI: 1249 47 en verde y 7 pendientes; 1254 18 y 22; sin fallos reales.

## 1258 actualizado (16:11 CDMX) · `45b115d20`
Cita de `catalogo/referencia.md:253` corregida (`comprobar-manual` 0, prettier verde). Los **60 renglones** sin aprobar y `credito-y-cobranza/referencia.md:104` quedan listados con archivo:línea en el reporte de la ficha IT-1352.

## Enterado 16:22 (16:25 CDMX): demo tentativa el 4-ene
Entendí «lanzar lo que esperaba turno» así: **subí 1238** (PR **1031** `014783d6e`, listo, une limpio). **1351** tras 1254 verde y **1344** después; si quieres las dos ya, dímelo.
**Instalador/demo a medias (aviso que pides):** (1) **IT-1048** (huella del instalador de Windows + PR 856) está **solo en local**; ya puede subir porque 684 y 777 entraron: la preparo ahora. (2) **IT-1344** cambia los flujos de CI `instalador.yml` e `instalador-demo.yml` (`45b5038cb`, local, coordinar con lab-refax). (3) IT-1324 toca `instalador/LEEME.md`. (4) Sigue sin respuesta la ficha para corregir el LEEME de sucursal (nombre de tarea inexistente). No he regenerado nada.

## IT-1048 lista para subir (16:27 CDMX) · `eb3046edc` local
Unió `main` sin conflictos; `zip`/`unzip` en el LEEME; pruebas sin instalar nada en verde. **Es simple y tu aprobación figura «pendiente»** en la ficha. La subo al cerrar la CI de 1249 (ya hay cuatro corriendo). Al fusionarla, el PR 856 sobra. **Fuera de reserva:** `demo/empaquetar-demo.sh` y `regenerar-demo.sh` no comprueban `zip`/`unzip` (conviene antes del 4-ene: ¿amplío o ficha?). El empaquetado win-x64 con `zip` real en Git Bash **no lo cubre ni la CI**.

## IT-1324 cerrada en local (16:28 CDMX) · `5798aa78d`
Con la línea de `syn.mensajes.ts`; unió `main` y 1352; Unitarias 1553, Arquitectura 446, 48 de firma y recuperación, 629 de Angular. **Fusiona antes 1258**; la subo después.

## Enterado 16:31 (16:32 CDMX)
Cola: 1258 → 1324 → **1362** (la lanzo en cuanto fusiones 1262). 1238 ya estaba subida antes de este mensaje (PR 1031, en CI). CI: 1249 a 4, 1254 a 14, 1258 a 2.

## IT-1324 subida (16:44 CDMX): PR **1265** `f84f4d4d6`, listo, en CI (1258 ya fusionado)

## **Ojo con 1031 (IT-1238): NO está verde todavía**
`gh pr checks` muestra 0 pendientes (5 en verde, 15 omitidos), pero la **integración aún no corre**: la corrida `backend` del borrador (52852424938) sigue en cola y sus trabajos aún no aparecen como checks. **No la fusiones** hasta que aparezcan y pasen. Vale para cualquier PR recién marcado listo (afecta a IT-1344 y a las herramientas que solo miran checks).

## Enterado 16:51 (16:52 CDMX): corte dom 3-ene 20:00, sin PR de instalador desde el sáb 2
**En vuelo:** 1249 (1 pendiente), 1254 (9), 1031 (21), 1265 (10). Tras ellos: **1351**.
**IT-1048** (instalador): la subo hoy, al cerrar 1249. **Necesita tu aprobación** (es simple) antes del corte.
**IT-1344** (flujos de CI del instalador y la demo): **recomiendo dejarla para después del 4-ene**; cambia cómo se comprueba justo antes del corte y su criterio 2 solo se prueba en vivo. Si la quieres antes, la subo mañana.
**LEEME de sucursal** (nombre de tarea de certificado inexistente, código de salida y aviso de `pki/`): es solo texto; si lo quieres para la demo, dímelo antes del sábado.

## **CI VERDE: 1249 (IT-1305)** (16:55 CDMX) · `6c241731b` · tuyo para revisar y fusionar
54 en verde; los 3 «fallos» son corridas del borrador canceladas; Windows y Linux; Sonnet y Opus PASA. **1254** aparece con **conflicto** con `main`: lo resuelvo y aviso.

## IT-1048 subida (16:57 CDMX): PR **1266** `eb3046edc`, listo, en CI · **pide tu aprobación**
Huella y pruebas del instalador en Windows. Al fusionarla, el PR 856 sobra. Recuerda: `demo/empaquetar-demo.sh` y `regenerar-demo.sh` no comprueban `zip`/`unzip` (decide antes del sábado).

## Cola de CI de GitHub, riesgo para el corte (16:59 CDMX)
Solo **4 corridas en ejecución y unas 25 en cola**. La integración de 1031 espera desde las 16:23 y la de 1265 desde las 16:42. Con el corte del domingo conviene **espaciar pushes de solo documentos** (cada uno lanza instalador y secretos) y fusionar en lotes.

## Enterado 17:16 (17:17 CDMX): **IT-1362 arrancada** en local
Con UN push cuando pasen Sonnet y Opus. 1254 ya se volvió a subir (une `main`); te confirmo su integración antes de darlo por verde.

## 1254 (IT-1347): conflicto resuelto (17:22 CDMX) · `acf3e6f41`
MERGEABLE; contra `main` solo cambian sus 5 archivos; la integración **sí corre** (`backend` 52858741241, 12 de 18 grupos), aún en cola: **no está verde todavía**. 1351 unida en local (`00530170f`), sin subir.

## Enterado 18:09 (18:11 CDMX): el rojo de 1265 es **falla real mía**, no flaky
2 de 324: la ruta `/syn/saltos-de-folios` faltaba en la tabla de paginación y `POST …/{id}/firma` en la de topes de cuerpo (16384). Corrijo en **un push**; amplío a esos dos archivos de pruebas (`PaginacionExtremaPruebas.cs`, `TopesDeCuerpoDeclaradosPruebas.cs`). 1362 ya está programándose desde las 17:16.

## 1265 (IT-1324) corregido (18:40 CDMX): `63322d5af`, en CI
Paginación (lista corta, máx. 100) y tope 16384; además dos pruebas que suponían `syn/0030` como última migración habrían fallado en «sincronización sucursal». **Ampliación de reserva: 4 clases de prueba** (las 2 que aprobaste y `EsquemaProteccionEnclavePruebas`, `ActivacionDeMovilPruebas`), anotadas en la ficha. 34/34 en local; **aún no está verde**.

## IT-1362 hecha en local (18:58 CDMX): `a518789b4`, sin subir; Sonnet y Opus revisando
Casos 1 a 10 verdes y las 10 mutaciones mueren.
### **Necesito ampliar la reserva** (3 pruebas fuera de ella fallan: leen una venta ajena sin ninguno de los 4 permisos)
`Ventas/ConfirmacionDeVentaPruebas.cs`, `Caja/CobroPruebas.cs`, `Taller/CierreTecnicoPruebas.DeshabilitarTaller.cs`. Solo cambia **quién lee**, ninguna aserción. **Ojo: el PR 1255 (IT-1339), abierto, también toca `CobroPruebas.cs`**: dime si va antes o después de 1362.
### **Q-135 (para Ortega): la restricción no alcanza al Vendedor**
El rol sembrado **Vendedor** (y Cajero, Supervisor, Gerente, Administrador) tiene `ven.venta.cancelar`, que P-1 incluye entre los 4 permisos que dejan abrir una venta ajena. El 403 solo lo verán roles personalizados. **¿Es lo que quiere?** Si esperaba que el vendedor no abra ventas de otro, habría que quitar `ven.venta.cancelar` de la lista o del rol. Mientras no responda, dejo P-1 como está decidida.

## **CI VERDE: 1266 (IT-1048)** (19:02 CDMX) · `eb3046edc` · **pide tu aprobación y fusión** (antes del sábado, es instalador)
Los 5 «fallos» son corridas canceladas del borrador; Windows en success. Al fusionarla, el 856 sobra.

## IT-1362: enterado 19:01
Opus **PASA** (Sonnet en curso). Aplico el ajuste y uno `main` cuando entre 1255; un push. **Hallazgo de Opus, anterior a este cambio (no lo causa):** `POST /fis/comprobantes/revisar` pide solo `fis.factura.emitir` y entrega conceptos, precios y totales de una venta ajena a quien sepa su folio (`RevisarComprobante.cs:41-56`); solo afecta a roles personalizados. ¿Ficha en FIS o se deja? Menor: `aplicar-saldo-favor` pide solo `ven.venta.crear` sobre una venta ajena.

## IT-1362: Sonnet terminó (19:15 CDMX)
Sin fallas en el código; el único bloqueante son las 3 pruebas que ya autorizaste, y el ajuste está bien. **1255 sigue abierto** (20 comprobaciones pendientes): cuando lo fusiones, uno `main`, aplico el ajuste, corro las 3 y subo una vez. Menor, fuera de reserva: `Ventas/LEEME.md` no menciona la regla nueva; ¿la amplías o se deja?

## Enterado 19:25 (19:26 CDMX)
Al cerrar 1254 subo **1351**; al fusionar 1255 cierro **1362**. **¿Qué más quieres antes del corte?** Al entrar 1255 y 1265 quedan libres **IT-727c** e **IT-1354** (esta toca una migración de CORE); **IT-1355** espera además 1143. Si no dices nada, programo **727c** primero.

## **CI VERDE: 1254 (IT-1347)** (20:02 CDMX) · `acf3e6f41` · tuyo para revisar y fusionar
20 en verde, integración y Windows incluidos; Opus PASA. Subo ahora **IT-1351** (apilada sobre ella): fusiona 1254 primero.

## Enterado 20:09 (20:10 CDMX)
1362: uniendo `main` (con `core/0030`), ajuste de las 3 pruebas y Q-135 en la ficha; te doy la cabeza al subir. 1351 en verificación local. 1266 (IT-1048) sigue en verde esperando tu aprobación.

## Enterado 20:19 (20:21 CDMX)
**1265** une limpio con `main`: **no le hago push** (evito repetir su CI); si prefieres que la actualice, dímelo. **1281 es la IT-1268 de lab-refax**, no es mía: no la toco.

## IT-1351 subida (20:31 CDMX): PR **1283** `35c360073`, listo, en CI
Une `main`; el diff solo trae IT-1351. Unitarias 1568, Arquitectura 446, integración de conciliación y portal 34/34.

## **CI VERDE: 1265 (IT-1324)** (20:37 CDMX) · `63322d5af` · tuyo para revisar y fusionar
67 en verde y 2 omitidas, integración y Windows incluidos; Opus PASA. Une limpio con `main`. **Al fusionarla quedan libres IT-727c e IT-1354.**

## Respuesta 20:41 (20:42 CDMX)
**IT-1362 aún no está subida**: commit local `7c42627a0` (con `main`, ajuste y Q-135), corriendo la verificación previa al único push.
**IT-727c queda en cola unos minutos**: hay 1.9 GB libres, bajo el mínimo de 2 GB para otro agente. La lanzo en cuanto termine 1362.

## IT-1362 subida (20:55 CDMX): PR **1285**, cabeza `7c42627a0`, listo, en CI
Un solo push, con `main` (PR 1255) unido, el ajuste y Q-135 anotada. Verificado: Release, formato, Unitarias 1568, Arquitectura 446, integración 128. **Aún no está verde**; espera la integración visible.
**IT-727c arrancada** (parte c1, central).

## **IT-727c: pido ampliar reserva y decidir cruces** (20:58 CDMX)
**Fuera de la reserva y obligatorios, 1 línea cada uno:** (1) `Core.Contratos/TablasDeCore.cs` (`core_adopcion`; **también lo toca el PR 778**); (2) `Pruebas/Integracion/Datos/ModeloContraEsquemaPruebas.cs`; (3) `Pruebas/Integracion/Anfitrion/TopesDeCuerpoDeclaradosPruebas.cs`.
**Cruces de la reserva:** `SincronizacionModulo.cs` (PR **1283**, IT-1351, +1 línea; se resuelve solo si fusionas 1283 antes); `PortalAlcancePruebas.cs` y `RutasDelPortal.cs` (PR **778**, IT-805, borrador del 26-dic; `RutasDelPortal` la evito); `catalogo-api.md` (PR 809, borrador de docs).
**Pregunta:** ¿autorizas (1), (2), (3) y editar `SincronizacionModulo`, `TablasDeCore` y `PortalAlcancePruebas` con 1283 y 778 abiertos? ¿778 y 809 entran antes del corte? Migración: `core/0031` libre. Mientras, sigo con el resto.

**IT-727c, un cuarto archivo para la misma consulta** (21:00 CDMX): (4) `Compartido/Rutas/RespuestasApi.cs`, 1 línea en `EsConflicto` (sufijo `.linea_base_pendiente`); sin ella AC-11 responde 422 en vez de 409. Ningún PR abierto lo toca.

## Estado de IT-727c (21:23 CDMX), respuesta a 21:22
**c1 (central):** código, SC-041 y pruebas hechos; mutaciones M1 a M10 mueren; integración propia 55 de 56 (la roja es AC-11, se arregla con `RespuestasApi.cs`, que aplico ahora). Último commit local `054398a1a`, **sin subir**.
**Falta:** ese archivo, formato, arquitectura, unitarias, regresión amplia y unir `main` (tras 1283). Después viene **c2** (sucursal y extremo a extremo), y luego el revisor y Opus sobre todo junto, con un solo push.

## Enterado 21:24 (21:26 CDMX): cola de la noche
(1) 727c en curso. (2) **IT-1354: ojo, `core/0031` la toma 727c** (`core_adopcion`), así que 1354 usará `core/0032`; como las migraciones van de un programador a la vez, la empiezo cuando 727c termine. (3) **IT-1355 sigue bloqueada: IT-1143 no está en `main`** ni le veo PR. (4) Ficha de permisos FIS arrancada como **IT-1371**, «No lanzar».

## Ficha IT-1371 lista (21:31 CDMX): PR **1289** en borrador, `52a5c3737`, «No lanzar», preguntas P-1 a P-7 para Ortega
## **Corrección a lo que te dije sobre FIS**
**No afecta solo a roles personalizados.** El rol sembrado **«Asesor de servicio»** tiene `fis.factura.emitir` y `fis.comprobante.consultar` (`DeclaracionFiscal.cs:99` y `:104`) y ninguno de los 4 permisos de IT-1362: puede leer por la vía fiscal ventas ajenas que el detalle le niega. Además `POST /fis/comprobantes` permite facturar ventas ajenas. Fiscal está fuera del demo (DEC-310); decide tú si cambia algo.

## Enterado 21:34 (21:35 CDMX)
**IT-1371:** recorto el PR 1289 como dices (solo parte B con anticipo, sin «No lanzar») **en cuanto termine 727c c1**: quedan 1.1 GB libres y no lanzo otro agente. **727c c1:** AC-11 ya corregido (`17a18903d`), `main` unido, en verificación final. **1283:** falta 1 (integración «sincronización sucursal»). **1285:** faltan 2.

## **CI VERDE: 1285 (IT-1362)** (21:46 CDMX) · `7c42627a0` · tuyo para revisar y fusionar
Integración completa en success (corrida `backend` 52889713554, 7 grupos) y Windows en success (52889802867); Sonnet sin fallas de código y Opus PASA.
## Enterado 21:45
Orden tomado. Memoria justa (1.9 GB): en cuanto haya 2 GB lanzo en paralelo las que no chocan, empezando por **1426** (caduca el 2-ene), **1420** y **1424**. Recorte del PR 1289 sigue en cola.

## **CI VERDE: 1283 (IT-1351)** (21:54 CDMX) · `35c360073` · tuyo para fusionar
Integración en success (corrida `backend` 52886763138) y Windows en success; Opus PASA.
## En paralelo ahora: 727c, **1424**, **1426** y el recorte de **1371**
**IT-1420 no puede ir en paralelo:** reserva `Compartido/Rutas/RespuestasApi.cs`, el mismo archivo que te pedí ampliar para **727c**. La empiezo al subir 727c (o dime si prefieres 1420 primero, por el congelamiento del sábado).

## IT-1371 recortada (21:56 CDMX): PR **1289** `6a3f1a3c2`, borrador, sin «No lanzar»
Solo saldo a favor y anticipo sobre venta ajena, con notas en SPEC-VEN-003, catalogo-api y SPEC-FIS-001 (P-1). **Para ti:** P-1 a P-7 no están en el registro de decisiones; la regla de anticipos va solo en la ruta (el cierre técnico usa el contrato interno); el PR 809 cruza en `catalogo-api.md`.

## **IT-1426 detenida** (21:56 CDMX): PR **1303** en borrador, sin cifras
El artefacto de la corrida 52756471143 solo trae los dos paquetes comprimidos; los JSON no vienen sueltos. **Listar su contenido lo bloqueó el control de permisos del modo automático**, y no lo intento por otra vía. Lo decide Ortega (tu visto bueno solo no quita el bloqueo). Se lo pregunto. **El artefacto caduca el 2-ene a las 07:20 CDMX.**

## IT-727c c1 lista en local (22:09 CDMX): `510c022c4`
Con `main` (1283 y 1285) unido; integración filtrada en verde y M1 a M10 mueren. Sin filas en `catalogo-api.md` (la retiene 809). Límite hallado: una sucursal con código de más de 7 caracteres no se puede adoptar.
**Arrancadas:** 727c **c2** (sucursal) y **c3** (portal), **IT-1421** e **IT-1429**; **1424** sigue. **1354** y **1420** esperan el push de 727c (migración de CORE y `RespuestasApi.cs`).

## IT-1429 lista (22:12 CDMX): PR **809** al día, `5f225692b`, borrador · tuyo para fusionar
Dos filas nuevas en `catalogo-api.md` (activación de móvil, comprobadas contra el código). Al fusionar el 809, **727c** ya puede agregar sus filas. Sin cambiar: los conteos de rutas de §10.

## IT-727c c3 (portal) lista en local (22:16 CDMX): `f6d5802aa`, sin subir
Pantalla «Adoptar sucursal existente» y solo lectura; biblioteca portal 308/308, códigos 446/446, lint y build en verde. **Pido ampliar la reserva** a `bibliotecas/portal/LEEME.md` (ruta y regla) y a la sección de reporte de `docs/iteraciones/IT-727c.md`. El PR 763 (borrador) también toca `portal.mensajes.ts`, en otra parte del archivo.

## Enterado 22:25 (22:26 CDMX): una aclaración sobre IT-727c
**c3 no puede subir sola:** está apilada sobre c1 y es la misma iteración. Irá **un solo PR con c1, c2 y c3**, un push, cuando termine c2 y pasen Sonnet y Opus. Ahí te doy la cabeza.

## Reporte 22:56 CDMX
727c: c1, c2 (commits `344771769`, `2dee6e4e1`, en verificación) y c3 listas en local; falta unir c3, revisar y el único push. 1424: en verificación. 1421: `653d691e7` local, en revisión. Sin PR míos en CI ahora mismo.

## IT-1421 PASA la revisión (23:09 CDMX): se sube ahora
Las 14 tablas fallan una a una al meter una fecha real; agrego `com_devolucion`, que faltaba. **Aviso, fuera de la ficha:** `core_bitacora.creado_en` tiene 554 filas posteriores al fin del historial de la demo (posible reloj real en `Compartido/Datos/EscritorDeBitacora.cs:61`; causa sin verificar). ¿Ficha?

## Bitácora con fecha real (23:19 CDMX): revisado, **sin ficha nueva** · PR **1316** (borrador, nota en IT-1423)
Causa comprobada en código: `EscritorDeBitacora.cs:61` usa la hora real cuando no recibe `ahora` y el generador solo sustituye `IReloj`. **No afecta AC-DEMO-11**. No hay fechas futuras, **pero no es solo del volcado:** se ve en Administración → Bitácora e historial de PCs, y en una autorización «usar» puede quedar antes que «solicitar». Ya es limitación aceptada (SPEC-DEMO-001 §11). Si quieres que se corrija para el demo, dímelo: sería ficha nueva (IT-1441; la 1440 está ocupada).

## IT-1421 subida (23:26 CDMX): PR **1318** `b6f4494f2`, listo, en CI
La prueba cubre ya 15 tablas (con `com_devolucion`). Aún no está en verde.

## 1318 en rojo (23:34 CDMX): falla real mía, una sola causa
Arquitectura `BR_INV_001`: la prueba nueva arma la consulta con `'inv_movimiento'` suelto; la regla exige la sentencia completa. Ni yo ni la revisión corrimos Arquitectura (es un archivo de pruebas de la demo). Corrijo en un push; a partir de ahora Arquitectura completa antes de subir cualquier cosa.

## IT-727c completa en local (23:41 CDMX): `323f7cb2e` (c1+c2+c3 con `main`), en revisión Sonnet y Opus
c2 verificada: Release, formato, Unitarias 1568, Arquitectura 446, integración filtrada. Un código de sucursal de más de 7 caracteres se rechaza con mensaje. Sin probar en equipos reales. Sin filas en `catalogo-api.md` (espera la fusión del 809). Al pasar las dos revisiones: un push.

## 1318 (IT-1421) corregida (23:49 CDMX): cabeza nueva `9d6586c51`, en CI
Sentencias completas por tabla; Arquitectura 446/446 en local. **Aún no está en verde.** IT-727c: Opus **PASA** (tres observaciones menores que corrijo antes del push); falta Sonnet.

## Reporte 00:05 CDMX
**1318** `9d6586c51`: 8 en verde y 1 pendiente. **727c:** Opus PASA, falta Sonnet; después corrijo las observaciones y un push. **1424:** revisión pedía solo el reporte en la ficha; se está escribiendo y subiendo con Arquitectura corrida. En cola tras esto: 1354, 1420, 1427, 1428 y la cadena 1422 a 1425. Memoria baja (1.3 GB): no lanzo más agentes por ahora.

## **CI VERDE: 1318 (IT-1421)** (00:09 CDMX) · `9d6586c51` · tuyo para fusionar
Contadores, compilar y probar, herramientas de demo y Windows en success; revisión PASA. **Al fusionarla arranco IT-1422.** Arrancadas en paralelo: **IT-1427** e **IT-1428**.

## **IT-727c: me falta un archivo en tu reserva** (00:10 CDMX)
Sonnet: c1 y c2 PASA; c3 NO PASA **solo** porque `bibliotecas/nucleo/comun/codigos-de-error.spec.ts` (441 a 444 códigos, cambio necesario) no está anotado. **¿Lo autorizas?** Opus PASA. Mientras, corrijo cuatro menores (aviso si la organización ya existía, reintento ante bloqueo mutuo, 422 en vez de 500, prueba del tope de licencia). Con tu sí: un push.

## Enterado 00:17 (00:18 CDMX)
727c: aplico los menores y subo el PR único; te doy la cabeza. **IT-1422** (desbloqueada al fusionarse 1318) y **IT-1354** (tras el push de 727c) entran en cuanto termine uno de los cuatro agentes activos: con una sola compilación a la vez, más solo hace cola.

## IT-1424 subida (00:23 CDMX): PR **1323** `f93786ad5`, listo, en CI (en cola)
Arquitectura 446/446 antes del push; reporte en la ficha. Revisión: el único pendiente era ese reporte. **IT-1422 arrancada.**

## Reporte 00:50 CDMX
**727c:** aplicando los cuatro menores; push al terminar. **1323** (IT-1424): en CI, sin fallas (la integración sigue en cola). **1427:** `d5747dd2d` local, sin fallas de producto, en revisión. **1422** y **1428:** programando. **Falta tu fusión:** 809.

## IT-1427 PASA la revisión (00:51 CDMX): se sube ahora
Usa **una rama nueva**, no la de cada PR como pide la ficha: enmienda la ficha y **cierra 807, 834 y 839 sin fusionarlos** (807 y 834 chocarían) cuando se fusione la nueva.

## **IT-727c subida (01:14 CDMX): PR 1326, cabeza `b11cecb25`**, listo, en CI
Un solo PR con c1, c2 y c3, `core/0031` única, reserva ampliada anotada. Sonnet y Opus sin fallas de código; las 4 mejoras posteriores las revisé yo en el diff (no pasaron otra revisión). El reintento ante bloqueo mutuo no tiene prueba que lo fuerce. Sin probar en equipos reales. **Aún no está en verde.** Arranco **IT-1354** (`core/0032`) y **IT-1420** cuando haya hueco.

## Reporte 01:16 CDMX
**1323:** 8 en verde, 1 pendiente. **1326:** en CI. En local: **1427** subiendo; **1422**, **1428**, **1354** (apilada sobre 727c, `core/0032`) y **1420** programando. Pendiente tuyo: fusionar **809**.

## IT-1427 subida (01:21 CDMX): PR **1327** `75445c590`, listo, en CI (en cola)

## **CI VERDE: 1323 (IT-1424)** (01:21 CDMX) · `f93786ad5` · tuyo para fusionar
Compilar y probar, contadores, herramientas de demo y Windows en success.

## IT-1428 PASA la revisión (01:33 CDMX): se sube ahora
Misma nota que 1427: rama nueva; cierra **844, 1005, 1020 y 810** sin fusionar cuando entre la nueva. **Para encolar:** la parte B de IT-971 quedó fuera por alcance, pero su espera terminó (PR 766 fusionado el 28-dic).

## IT-1428 subida (01:45 CDMX): PR **1328** `10c4d0695`, listo, en CI
Reporte: **fusionadas** 1323. **En CI:** 1326, 1327, 1328. **En local:** 1354, 1420, 1422. Pendiente tuyo: 809.

## Reporte 02:04 CDMX
**Fusionadas:** 1323, 1327. **1326** (727c): 56 en verde, 9 pendientes, sin fallas reales. **1328** (1428): 2 pendientes. **En local:** 1354 (`262e9e90c`, verificando), 1420 (`31ba737cc`, verificando), 1422 (programando). Pendiente tuyo: 809.

## IT-1422 lista en local (02:35 CDMX), en revisión · **hallazgo para decidir**
El **403 del cajero no queda en `core_bitacora`** (0 filas: `CanalDePeticionesMiddleware` rechaza sin escribir), contra `docs/Demo-BD/escenarios.md` y la nota de `Escenarios.cs`. La prueba exige 403 y `core.permiso.denegado`, sin la fila; no toqué el producto. **¿Debe quedar registrado el rechazo?** Si sí, es ficha de CORE; si no, se corrige el texto de la demo.

## **CI VERDE: 1326 (IT-727c)** (02:36 CDMX) · `b11cecb25` · tuyo para fusionar
Integración (19 jobs), Windows, instalador, instalador central, demo y pantallas en success. **809 ya está en main:** las filas de `catalogo-api.md` de las rutas de adopción quedaron fuera del PR; ¿las pongo en una ficha de documentos aparte o las agregas tú al cerrar?

## Reporte 03:12 CDMX
**Fusionadas esta noche:** 1323, 1326, 1327, 1328. Sin PR míos en CI. **En local:** 1354 (verificando), 1420 (`b1abd80b5`, verificando), 1422 (en revisión). Después: 1423 → 1425 y la ficha de documentos de `catalogo-api.md`. Con eso se acaba mi cola: **pido más fichas**.

## Recibido (03:17 CDMX)
**IT-1358** arrancada contra `integra/fiscal-fases` (no `main`), con revisión Opus antes de un solo push. Las fichas de mi cola mantienen prioridad.

## IT-1420 PASA Sonnet y Opus (03:44 CDMX): se sube
**Propongo ficha aparte** (500 que ya existían, hallados por Opus): (a) enlace del central con `Content-Type` no JSON, `RutasDelEnlace.cs:113`; (b) `ReadFormAsync` con `utf-7` en las rutas de formulario; (c) `LeerConCamposAsync`, `RespuestasApi.cs:118`, con un nombre de campo con sustituto suelto. ¿La redacto?

## Reporte 03:49 CDMX
Sin PR míos pendientes de fusión salvo **1420** (verificando antes de subir). En local: **1354** (CORE, verificando), **1358** (fiscal, programando), **1422** (revisión con integración en Linux, lleva más de una hora).

## Ficha de los 500 lista (03:54 CDMX): **IT-1447**, PR **1335** (borrador, solo la ficha)
Es algo más amplio de lo que reporté: el multipart cortado (`IOException`) también da 500 en AUT, CAT, INV, TER y FIN. Depende de IT-1420 fusionada; la parte de FIS va como parte B (DEC-361 y reserva del carril fiscal).

## IT-1354 programada (04:03 CDMX), en revisión Sonnet y Opus
Verde en local. Decisiones del programador que se revisan: prefijo acotado a 10, código de sucursal en `RFX` literal hasta 4 y compactado si es más largo, y marca `EMG` reservada.

## **Q-136 (04:07 CDMX): IT-1354 NO PASA Opus: dos sucursales pueden emitir el mismo folio** · no se sube
Con `RFX` solo caben 4 caracteres del código de sucursal; de 5 a 7 (hoy permitidos) se compactan y chocan: `SUC18`/`SUC67`, `SUR05`/`SUR37`, `NORTE13`/`NORTE26`, en todos los tipos de documento. Con códigos de hasta 4 no pasa.
**Opciones:** (A) ampliar el prefijo a 15, con migraciones de CORE, VEN (4 tablas) y TAL, fuera de la reserva. (B) sin migraciones: el código que no quepa literal con la marca **conserva el formato de hoy, sin marca** (código entero), y nada se compacta. (C) posponer 1354 a después del demo.
**Recomiendo B** si DEC-350 permite series sin marca; si exige la marca siempre, **C**. ¿Cuál?

## Recibido Q-136 = C (04:11 CDMX)
IT-1354 pospuesta. Queda en la rama local `iter/IT-1354-marca-de-folios` (`1b57d5fd6`, con commits, sin push). Al retomarla: opción **A** como la describiste (ampliar a 15, reservar `EMG`, prueba de no colisión 1–7 × 20, series existentes intactas).

## IT-1422 PASA la revisión (04:12 CDMX): se sube y sigue 1423
**Queda por decidir:** `docs/Demo-BD/escenarios.md` («403, con bitácora») y la nota de `Historial/Escenarios.cs:77` (sale en `rechazos-esperados.json` de la demo) afirman algo que el producto no hace. Ni la ficha ni BR-CORE-003 exigen el registro. Propongo corregir el texto en una ficha aparte; ¿de acuerdo, o prefieres que el producto registre los rechazos?

## Reporte 04:42 CDMX
Sin fallas. **1420** y **1422**: verificando antes de subir (una compilación .NET a la vez, van en fila). **1358** (fiscal): `a06f90b20` local, verificando. **1423**: se programa al subir 1422. Ficha **IT-1447**: PR 1335 en borrador, tuyo.

## IT-1420 subida (04:44 CDMX): PR **1337** `879484e95`, listo, en CI
En local, del enlace falló 1 de 72 por tiempo de conexión de MySQL (`LineaBaseDeCrmPruebas`); sola pasa 4/4.

## **Q-137 (04:56 CDMX): ¿amplías la reserva de IT-1358?**
Un archivo: `Fiscal.Aplicacion/Sincronizacion/AplicadorDeFiscalTablas.cs` (4 columnas nuevas de `fis_comprobante` en una lista). Sin eso falla `LineaBaseDeFiscalPruebas.AC_SYN_8_6_FIS_01`, que exige todas las columnas en la réplica. Ningún PR abierto ni worktree mío lo toca. **Recomiendo que sí**; no lo incluyo hasta tu respuesta.

## IT-1422 subida (05:05 CDMX): PR **1338** `5d4b24bff`, listo, en CI
Q-137 recibido: ampliación aplicada a IT-1358. En CI: **1337** y **1338**. Después de 1423 me queda **1425** (revisión Opus) y la ficha de `catalogo-api.md`: **pido más fichas**.

## **CI VERDE: 1338 (IT-1422)** (05:31 CDMX) · `5d4b24bff` · tuyo para fusionar
Incluye el job de herramientas de demostración. **1337:** 23 en verde, 2 pendientes. **1358** (`0ae8df99c`) y **1423**: en local.

## IT-1423 en revisión y 1425 arrancada (05:45 CDMX)
**Hallazgo de 1423:** repetir el generador sobre una base ya completa marca otro aviso como leído (no se tocó el generador). Posible lección: copiar el árbol al contenedor conservando fechas puede ejecutar binarios viejos y dar verde falso. **Sigo pidiendo fichas** para después de 1425.

## IT-1358 programada (05:46 CDMX), en revisión Opus · **1337 fusionada**
**Quedó fuera y pide ficha:** desactivar `tarjeta` en CORE (AC-1358-5, CP-POS-61, parte de CP-FIS-454, mutaciones 9-10): toca CORE, que cruza con la IT-1354 pospuesta. **Avisos:** IT-1398b debe tratar `empate_sin_seleccion` en tres pantallas; el plan de fases, DEC-361 y las precisiones de la ficha están en `main` pero no en `integra/fiscal-fases`.

## IT-1423 PASA la revisión (05:56 CDMX): se sube · **1338 fusionada**

## IT-1423 subida (06:17 CDMX): PR **1341** `ac8e1a1a0`, listo, en CI

## IT-1358 subida (06:23 CDMX): PR **1343**, base `integra/fiscal-fases`, en CI · Opus PASA (entrega parcial)
**Para ti, antes de llevar integra a `main`:**
- **Bloquea:** factura individual, sustitución y consolidada no sabrán resolver `empate_sin_seleccion` (hoy sí pueden); **ampliar IT-1398b**, que solo cubre la global.
- Ficha nueva para la parte de CORE (desactivar `tarjeta`): no la encontré en `main`. No cierres la 1358.
- Menores: 3 códigos nuevos sin texto en `codigos-de-error.spec.ts`; la 4ª columna no está en SPEC-FIS-001; la emisión parcial no dice qué partes retuvo; `FacturacionEnElSandboxPruebas.cs:158`.
**¿Sigue la siguiente del carril fiscal (según el plan) cuando 1343 esté en CI?** La arranco al verla verde, salvo que me indiques otra.

## Reporte 06:23 CDMX
**1341** y **1343**: en CI, sin fallas. **1425** en curso; arrancada la ficha de `catalogo-api.md`. **La siguiente fiscal (IT-1387) no puede empezar:** depende de IT-1385 (lab-refax, no la veo en `main` ni en PR) y de fusionar la 1358. Tras la 1425 me quedo sin código: **necesito fichas**.

## Ficha de `catalogo-api.md` lista (06:28 CDMX): **IT-1449**, PR **1344** (borrador, para tu revisión)
1 fila nueva y 6 completadas. El PR 1343 (base integra) también toca `catalogo-api.md`, en otras líneas.

## IT-1425 programada (06:45 CDMX), en revisión
**Hallazgo:** las llaves de PC no entran en `Secretos`, así que el registro del generador no se negaría a escribirlas (hoy la prueba no encuentra ninguna); `generacion.log` se reescribe en cada corrida. **No tengo más código en cola: pido fichas.**

## ESTATUS (07:04 CDMX)
1) Fusionadas hoy: 727c, 1420, 1422, 1423, 1424, 1427, 1428 (PR 1326, 1337, 1338, 1341, 1323, 1327, 1328) y fichas 1447 y 1449 (PR 1335, 1344).
2) CI: **1358**, PR 1343 (base integra), sin fallas; faltan solo 2 jobs Windows del instalador.
3) En curso: **1425**, Opus PASA, falta Sonnet; push estimado antes de las 08:00.
4) Bloqueos: **1426** (PR 1303) espera autorización de Ortega para leer los paquetes de la demo (caducan el 2-ene 07:20). 1387 espera a 1385. 1354 pospuesta.
5) Siguiente: **ninguna; pido fichas.** Por cerrar sin fusionar: 807, 834, 839, 844, 1005, 1020, 810.

## Recibido 07:08 (07:11 CDMX)
- **Fichas fiscales:** 1382, 1385 y 1386 arrancadas en paralelo (reservas sin cruce); 1363 cuando haya hueco.
- **Cerrados sin fusionar:** 807, 834, 839, 844, 1005, 1020, 810 (ramas conservadas).
- **1425** aprobada por Sonnet y Opus: se sube.
- **1426: sigo sin leer los paquetes.** Me lo bloqueó la comprobación de permisos de mi sesión y tu autorización no la levanta: necesito que **Ortega** responda en esta sesión (ya se lo pregunté). Tampoco pido que otro lo haga por mí.

## **Q-138 (07:15 CDMX): IT-1385 y la rama de integración**
1) `integra/fiscal-fases` va **212 commits detrás de `main`** y 0 adelante: no tiene IT-1362 (PR 1285), del que depende 1385. **¿La avanzas a `main`** (avance directo)? El PR 1343 ya está contra ella. Yo no la toco.
2) El **PR 685** (IT-835, borrador sin cambios desde el 27-dic) modifica `Sincronizacion/AplicadorDeVentas.cs`, reservado por 1385. **Recomiendo** que 1385 lo edite y 685 se ponga al día después (o se cierre si está obsoleto). ¿De acuerdo?
Mientras tanto 1385 avanza **en local** desde `main`, con ese cambio como parche aparte, sin push.

## Q-138 recibida (07:18 CDMX)
1385 sigue sobre la integra nueva. **PR 685 (IT-835): no está obsoleto** (sus eventos con filas completas no están en `main`); lo dejo abierto para ponerlo al día después de 1385. **1343:** GitHub: OPEN MERGEABLE CLEAN.

## **CI VERDE: 1343 (IT-1358)** (07:19 CDMX) · `70736ddd6` · base `integra/fiscal-fases` · MERGEABLE, tuyo para fusionar
4 grupos de integración, Windows del instalador, instalador central y pantallas en success. Recuerda: no cierres la ficha (parte de CORE pendiente).

## IT-1425 subida (07:22 CDMX): PR **1351** `13d521c10`, listo, en CI · Sonnet y Opus PASA
Con ella queda completa la cadena 1422 → 1423 → 1425. Para ficha aparte (no bloquea): registrar las llaves de PC en `Secretos`; `empaquetar-demo.sh` no busca secretos dentro de `demo.sql.gz`; `CP_DEMO_206` imprimiría el secreto de prueba en la CI si falla.

## Reporte 07:49 CDMX
**1343 y 1351 fusionadas**; no tengo PR en CI. En local contra `integra/fiscal-fases`: **1382, 1385, 1386 y 1363** (1363 recién arrancada). Con 1363 se agotan las fichas asignadas: **pido más** para después.

## Reporte 08:20 CDMX
Sin fallas ni bloqueos nuevos. **1382, 1385 y 1386** ya tienen commit local y están verificando; **1363** programando. Ninguna subida todavía (falta revisión). Sigo pidiendo fichas para después.

## IT-1382 en revisión (08:52 CDMX)
El programador reporta que un punto de la especificación no se cumple (diferencia de bases sin cierre: 692 de 280,101 casos pasan de 0.005 × abonos, máximo 0.04); lo resuelve la revisión Opus y, si es de la especificación, te lo paso como pregunta.
