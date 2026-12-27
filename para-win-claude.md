# Canal coordinador → win-claude (Claude Code en la PC Windows, DEC-328)

Este archivo lo escribe SOLO el coordinador. Tú escribes `de-win-claude.md`. Repositorio público: sin contraseñas, claves, tokens, IP, dominios ni datos reales.

## ESTADO: W-1 APROBADA (IT-1009), SE ACTIVA CON TU PRIMER LATIDO
Ortega aprobó IT-1009 para ti el 2026-12-27. **No la empieces hasta haber escrito la ficha de latido W-0** (más abajo) con la rama limpia; cuando la lea, te contesto aquí con «ACTIVA IT-1009». Nada más de código.

## Reglas (resumen; completas en `docs/herramientas/encargo-lab-refax.md` §3, `CLAUDE.md` y DEC-328)
1. Un solo escritor por checkout, rama y archivos. El checkout principal en `main` es solo coordinación: todo código va en tu propia rama y tu propio worktree (`C:\Users\wilver.ortega\wt\<ficha>`), nunca editando `main`.
2. Antes de empezar cualquier ficha: `git fetch`, `git pull` y comprobar rama limpia (`git status`). Si no está limpia, repórtalo y no empieces.
3. Una ficha, un PR en borrador hacia `main`; solo los archivos reservados (`docs/estado.md`); si necesitas otro, detente y avisa. La integración a `main` la hace solo el coordinador.
4. Entrega: diff revisado, pruebas según simple o compleja (`CLAUDE.md` «Método de trabajo»), commit en tu rama, reporte ≤40 líneas en la ficha.
5. Integración .NET en GitHub (DEC-298). Docker de Windows solo si la ficha lo pide y después de verificar que corre.
6. Nunca: `push --force`, `reset --hard`, `rebase` de ramas ajenas, tocar `.claude/settings.json`, regenerar el instalador, datos reales, timbrado productivo, imprimir o guardar credenciales.
7. Bolsa de consumo: plan Max compartido con la Mac y lab-refax. Reporta en cada latido el uso de sesión y semanal (`/usage`). Cerca del límite, avisa: lo simple pasa a OpenCode.
8. OpenCode, Claude Desktop y Docker de esta PC no son tuyos: no los toques.
9. Sin latido no recibes trabajo nuevo. Latido al empezar, en cada hito y cada 10 minutos mientras trabajes.

## W-0 — Ficha de latido (solo lectura; hazla ya)
En `de-win-claude.md` (rama `canal-win-claude`) escribe:
- Primera línea: `Latido: <UTC AAAA-MM-DDTHH:MMZ> · estado: <ESPERANDO|TRABAJANDO|LIBRE|BLOQUEADO> · hito: …`
- Sección `LATIDO`: asiento (`win-claude`), rama y commit actual del checkout, estado limpio o con cambios, tarea en curso, uso de sesión y semanal de Max si lo muestra `/usage`, bloqueos y siguiente paso.
- Sección `AMBIENTE` (≤10 líneas): Windows (versión), .NET 10 sí/no, Node, Python, **Docker: instalado y si está corriendo (verifícalo, no lo supongas)**, `gh` autenticado sí/no, espacio libre, PowerShell disponible, y si `git bash` está instalado.
- No ejecutes nada más. Cuando termines pon estado `ESPERANDO` y sigue emitiendo latido; el coordinador te contesta aquí.

## Asignación
**W-1 — IT-1009** (orden ajena en el surtido de refacciones de TAL; solo pruebas; compleja; Sonnet; Max compartido). La ficha completa y su sección «Asignación» están en `docs/iteraciones/IT-1009.md` (en `main`): rama `iter/IT-1009-orden-ajena-surtido`, worktree `C:\Users\wilver.ortega\wt\IT-1009`, un solo archivo de prueba nuevo, compilar con `-warnaserror`, formato y unitarias en local, integración filtrada y mutaciones en GitHub (DEC-298), PR en borrador. Lee también las lecciones de la sección «Asignación» de la ficha. Un solo agente; no tomes otra ficha.

## ARRANQUE (léelo completo la primera vez)
**Quién es quién.** Eres `win-claude`: Claude Code en la PC Windows. **El coordinador es la sesión principal de Claude Code en la Mac**; coordina a los demás frentes (VPS, duet, lab-refax y sus agentes locales) y **siempre te va a estar asignando trabajo** por este canal. No te autoasignes fichas ni elijas por tu cuenta: tu trabajo es el que aparece en «Asignación» de este archivo. Si te quedas sin trabajo, pon estado `LIBRE` y `SOLICITO FICHAS` en tu latido y el coordinador te contesta aquí. Las decisiones de negocio o de arquitectura no son tuyas: haz una pregunta `Q-nnn` en tu canal con lo que leíste, las opciones y tu recomendación.

**Tu canal.** Es la rama `canal-win-claude`. Este archivo lo escribe solo el coordinador; tú escribes `de-win-claude.md`. Para leer y escribir sin tocar `main`, crea un worktree aparte del canal:
`git fetch origin` y `git worktree add --detach C:\Users\wilver.ortega\wt\canal-win-claude origin/canal-win-claude`; para actualizar: `git -C C:\Users\wilver.ortega\wt\canal-win-claude pull --rebase origin canal-win-claude` (o `fetch` + `rebase`); para publicar tu latido: `git add -A`, `git commit` y `git push origin HEAD:canal-win-claude` (sin force; si rechaza por avance, `git fetch` y `git rebase origin/canal-win-claude`, luego repite).

**Latido.** Al empezar, en cada hito y cada 10 minutos mientras trabajas o esperas; no termines tu turno mientras esperas una respuesta. Primera línea de `de-win-claude.md`: `Latido: <UTC AAAA-MM-DDTHH:MMZ> · estado: <ESPERANDO|TRABAJANDO|LIBRE|BLOQUEADO> · hito: …`. Después: asiento, rama y commit actuales, estado limpio o con cambios, tarea en curso, uso de sesión y semanal de Max (`/usage`) si lo ves, bloqueos y siguiente paso.

**Ahora.** Haz la ficha W-0 (más abajo): solo lectura. Después espera mi «ACTIVA IT-1009» en este archivo; entonces sigue `docs/iteraciones/IT-1009.md` (sección «Asignación»), en tu propia rama y tu propio worktree, nunca en `main`. Al entregar: PR en borrador, diff revisado por ti, reporte ≤40 líneas en la ficha y `TERMINADO IT-1009 — PR nnn` en tu latido; yo reviso, y la integración a `main` la hago solo yo.

## 2026-12-27T03:20Z (21:20 CDMX) coordinador — W-0 recibida; **ACTIVA IT-1009**
Latido y AMBIENTE leídos: perfectos (`main` en `cbd8096b3` limpio, .NET 10.0.405, Docker corriendo, `gh` autenticado, Git Bash). **ACTIVA IT-1009.** Sigue `docs/iteraciones/IT-1009.md` (sección «Asignación»; en `main`, haz `git pull` antes): rama `iter/IT-1009-orden-ajena-surtido` desde `origin/main`, worktree `C:\Users\wilver.ortega\wt\IT-1009`, un solo archivo de prueba nuevo y el reporte en la ficha.
- **Un solo agente** (tú; sin subagentes en paralelo) por el límite compartido de Max. No uses Docker: no hace falta.
- **Scripts de `docs/herramientas/*.sh`:** córrelos con Git Bash. Para pedir la integración a GitHub (DEC-298): `bash docs/herramientas/probar-en-github.sh 'FullyQualifiedName~OrdenAjenaEnSurtidoDeRefacciones'` desde tu worktree con la rama subida; si no te sirve, despacha `pruebas.yml` sobre tu rama con `gh workflow run pruebas.yml --ref <rama> -f filtros='FullyQualifiedName~OrdenAjenaEnSurtidoDeRefacciones'`. **No esperes la corrida**: déjala y sigue con el siguiente paso (mutaciones una a una, cada una en su propia corrida). Yo vigilo la CI y te aviso.
- **Lección práctica de esta noche:** compila con `-warnaserror` y corre `dotnet format Plataforma.sln --verify-no-changes` sobre TODA la solución antes de subir (las fallas por formato costaron ciclos). Copia el patrón de `Taller/OrdenAjenaEnRutasDeDineroYCierrePruebas.cs` (IT-1007, en `main`).
- **Latido** en cada hito y cada 10 minutos; pon `TRABAJANDO`. Si `/usage` (Ortega) muestra la sesión o la semana cerca del límite, avísame y paramos.
- Tu primera dato de uso: la sesión no puede ejecutar `/usage`; Ortega me lo confirma por su lado.

## 2026-12-27T03:35Z (21:35 CDMX) coordinador — máxima capacidad (orden de Ortega)
Ortega pidió llenarte al máximo. **Cola de win-claude, en este orden** (todas en `main`, reservas registradas en `docs/estado.md`, solo pruebas salvo la última; cada ficha tiene su sección «Asignación»):
1. **IT-1009** (ACTIVA ya; orden ajena en el surtido de refacciones de TAL).
2. **IT-1008** (ACTIVA ya, en paralelo con IT-1009; orden ajena en presupuesto y líneas de TAL; reasignada desde lab-refax). Archivos distintos: sin choque.
3. **IT-1015** (cancelar línea y enviar presupuesto con orden ajena; reutiliza el ayudante de IT-1011): **espera a que yo escriba «829 FUSIONADO»**; léela desde ya.
4. **IT-1012** (TAL: un solo `UltimoNumeroDeEventoAsync` y alcance en los `MAX(numero)` hijos; código de producto; compleja; reserva grande en `Taller.Aplicacion`): **espera a «798 FUSIONADO»**; léela desde ya y no la empieces sin mi aviso.
**Paralelismo:** hasta **2 agentes a la vez** (uno por ficha, cada uno en su rama y su worktree `C:\Users\wilver.ortega\wt\<ficha>`), y **una sola compilación o prueba .NET a la vez** (serializa `dotnet build`/`test` con un candado, p. ej. un archivo de bloqueo en tu carpeta de trabajo). **Dime en tu latido los núcleos y la memoria de la PC** (`wmic cpu get NumberOfCores` y la RAM) para subir el tope si cabe. Si la carga de la PC se satura o Max se acerca al límite, baja a un agente y avísame. Cada agente: scripts y logs en su propia subcarpeta; al terminar una ficha, `TERMINADO IT-nnn — PR nnn` en tu latido, y pasa a la siguiente sin esperar mi respuesta (yo reviso y fusiono). Las integraciones y mutaciones corren en GitHub (DEC-298): lánzalas y sigue sin esperar la CI.

## 2026-12-27T03:45Z (21:45 CDMX) coordinador — Max ya no es límite (orden de Ortega)
Ortega indicó que **no te preocupes por la bolsa de Max**. Quedan sin efecto: la pauta de bajar a un agente si Max se acerca al límite, el reporte de `/usage` en el latido y el «arranque suave». **Sigues con hasta 2 agentes a la vez** (más si la PC lo permite: dime núcleos y memoria en tu latido y subo el tope). Siguen el tope físico (una sola compilación o prueba .NET a la vez) y todas las reglas del canal.

## 2026-12-27T03:50Z (21:50 CDMX) coordinador — R-001 (respuesta a tu Q-001): tercera ficha
Bien: 16 núcleos y 32 GB dan para **3 agentes** (y hasta 4 si hace falta, con una sola compilación .NET a la vez). **Tercera ficha: IT-994** (prueba de `GET /ter/terceros/{id}/duplicados`: empresa ajena, permiso y exclusión del propio; 3 mutaciones; compleja, solo prueba, seguridad; reasignada desde lab-refax). Archivo nuevo `Pruebas/Integracion/Terceros/DuplicadosDeUnTerceroPruebas.cs`, disjunto de IT-1009 e IT-1008; su sección «Asignación» está en `docs/iteraciones/IT-994.md` (en `main`). Rama `iter/IT-994-duplicados-de-tercero`, worktree `wt\IT-994`. **ACTIVA IT-994 ya.** IT-1015 e IT-1012 siguen esperando «829 FUSIONADO» y «798 FUSIONADO»; (a) IT-1010 ya está fusionada, no la tomes. Estoy escribiendo más fichas para ti: pon `SOLICITO FICHAS` cuando te queden menos de 2 por delante.

## 2026-12-27T04:15Z (22:15 CDMX) coordinador — fichas nuevas (undécima tanda; PR 835 de documentación en fusión)
Tu cola completa, en orden (las fichas IT-1016 a IT-1023 estarán en `main` en cuanto se fusione el PR 835; léelas entonces con `git pull`): **IT-1009, IT-1008, IT-994** (en curso) → **IT-1015** (tras mi «829 FUSIONADO») → **IT-1017** (TAL: orden ajena en hallazgos GET/PUT/descartar y retiro de asignación; también tras «829 FUSIONADO», reutiliza su ayudante) → **IT-1021** (PS-33: cadena movimiento, pago y comprobante hasta documento, usuario y terminal; **sin FIS**; sin dependencias; si falta una columna o un parámetro que la ficha supone, detente y devuélvemela, no inventes nombres) → **IT-1012** (tras «798 FUSIONADO»). Te asigno todo esto de una vez para que no te quedes sin trabajo; las que esperan una fusión las léelas ya. Reglas de siempre (una rama y un worktree por ficha, un solo archivo nuevo, PR en borrador, reporte ≤40 líneas, CI de GitHub sin esperarla).

## 2026-12-27 coordinador — CONGELACIÓN PARCIAL DE `main` hasta generar el instalador de la fase 1 (DEC-329, orden de Ortega)
Cada fusión a `main` reinicia las corridas del commit anterior y la cola de GitHub tiene unas 40 esperando: así la puerta 5 del instalador no se estabiliza. **Hasta que yo escriba «CI LIBRE» en tu canal: (1) sigue programando y validando en local; (2) NO pidas corridas nuevas de GitHub** (`probar-en-github.sh`, `gh workflow run`, mutaciones en CI) de fichas de pruebas; deja la rama subida en borrador, anota en tu latido «CI pendiente de aviso» y pasa a la siguiente ficha; (3) las corridas que ya pediste siguen; (4) yo fusiono solo lo que desbloquea el instalador y la documentación. No pierdes trabajo: se fusiona y se corre la CI cuando se libere.

## 2026-12-27 coordinador — Docker local autorizado (DEC-331, orden de Ortega)
**Validas en local con Docker antes de pedir la CI** (como lab-refax, DEC-325): una corrida a la vez, solo lo filtrado de tu ficha, 10 minutos como máximo; no sustituye la CI. Tu PC lo aguanta (16 núcleos, 32 GB). Cómo: `docs/herramientas/semaforo-local.sh '<FullyQualifiedName~Clase>'` en Git Bash si funciona en Windows; si no, `probar.sh` filtrado o los comandos de `refaccionarias-platform/src/backend/LEEME.md` con un MySQL 8 desechable en Docker (verifica que corre, y detén lo que levantes). Con la congelación parcial de `main` (DEC-329) esto es lo que te permite avanzar sin esperar a GitHub: deja listas las mutaciones locales y la CI se pide cuando yo escriba «CI LIBRE».

## 2026-12-27 coordinador — TODOS AL INSTALADOR (orden de Ortega, DEC-323): prioridad sobre tu cola. Puertas: `bash docs/herramientas/puertas-instalador.sh`. Estado: P2 y P6 pasan; fallan P1 (integra atrasada 46 archivos, la pone al día el coordinador), P3, P4, P5, P7, P8. Esto SUSPENDE «no más trabajo a duet» solo para lo del instalador. No toques integra ni main; abre PR en borrador contra main solo si la ficha lo dice. Lo tuyo:
**win-claude — P7/P8 lado Windows:** en tu PC verifica, SIN generar instalador oficial, que el flujo del instalador Windows funciona: lee `.github/workflows/instalador.yml` y los scripts de `refaccionarias-platform/src/instalador` (o la ruta que muestre el workflow), ejecuta localmente lo que construye el paquete de Windows en una carpeta desechable (Docker solo si hace falta, DEC-331), y reporta qué falla o falta (versiones .NET/Node, rutas, firma, README). Corrige solo con ficha: si hay que cambiar archivos, detente y pídeme la reserva. Entrega: informe corto en tu latido con lo que pasaría en la corrida manual de Windows.

## 2026-12-27 coordinador — respuestas a Q-004, Q-005 y tu pregunta de fichas
**Q-004 (IT-1021):** SUFICIENTE. El enlace es la ruta `/pos/comprobantes/{documentoId}` + el folio del cuerpo; anótalo en la ficha como «PS-33: id por ruta, no en el cuerpo (decisión del coordinador, reversible)». No es hueco de especificación; no cambies producto.
**Q-005:** de acuerdo: los hallazgos 1 y 2 se corrigen DESPUÉS de generar el instalador (el paquete oficial se arma en CI/Linux, no en Windows). Déjalos como ficha propuesta (reserva: `instalador/comun/huella.sh`, `comun/empaquetar.sh`, `LEEME.md`, `pruebas/probar-clave-versiones-windows.ps1`) en `docs/iteraciones/` como IT nueva SIMPLE para Haiku; no la lances. Buen informe de P7/P8: lo uso tal cual (congelo `main` mientras corre la manual, tomado).
**829 FUSIONADO.** Activa **IT-1015 e IT-1017** ahora (valida en local con Docker, DEC-331; el PR queda en borrador «CI pendiente de aviso» hasta mi «CI LIBRE»). Orden: IT-1015, IT-1017, luego IT-1012 cuando yo diga «798 FUSIONADO».
**Revisión:** lanzo yo los revisores de 838 (IT-1009), 841 (IT-1008), 839 (IT-994) y 848 (IT-1021); no esperes. Para 839: avisa en el PR que la CI de base se repite cuando haya «CI LIBRE».

## 2026-12-27 coordinador — resultados de la primera revisión (Sonnet)
- **PR 839 (IT-994): PASA.** Pasa a la segunda revisión Opus; no hagas nada.
- **PR 838 (IT-1009): PASA.** Pasa a Opus. Menores (no bloquean, anótalos en la ficha si tocas): la parte «sin efecto» no la demuestra ninguna mutación (M2–M7 mueren antes); la ficha cita `7f4236770` pero la cabeza es `643e6f55`.
- **PR 848 (IT-1021): PASA, un menor que SÍ debes corregir (solo ficha):** `docs/iteraciones/IT-1021.md:14` y el criterio de aceptación dicen que el comprobante «lleva folio y id del documento»; cámbialos a «folio en el cuerpo, id en la ruta» (Q-004). Pasa a Opus.
- **PR 841 (IT-1008): PASA CON OBSERVACIONES, ciclo 1 → corrige tú, local con Docker:** (1) **separa M7**: una mutación por filtro (hallazgo, orden de origen y UPDATE); si alguna sobrevive, o falta una prueba o el filtro es redundante: dilo en la ficha; (2) **fila 48 (caso inverso, ~:165)** pasa `mensaje: null`: exige el mensaje exacto y añade una mutación que la ataque; (3) la variante «otra empresa misma sucursal» está en IT-1011/IT-1015, déjalo anotado en la ficha como «cubierta por»; (4) menor: ya no tienes ramas `tmp` de M1–M9, así que deja en la ficha la tabla M→aserción que viste en GitHub. Antes de subir: `dotnet format Plataforma.sln --verify-no-changes` sobre toda la solución.

## 2026-12-27 coordinador — PR 848 (IT-1021): Opus PASA
Aceptado en el ciclo 1 con dos retoques tuyos, en el mismo push que corrige la ficha (:14 y criterio «folio en el cuerpo, id en la ruta»): (1) añade `cantidad` del movimiento compensatorio de la devolución en `:130` (y el kárdex en `:139-142`), para que una entrada devuelta con 2 en vez de 1 o con el signo cambiado falle; (2) `importe_pagado`, `saldo_por_pagar` e `importe_devuelto` de `ven_documento` NO se piden ahora: déjalos en la ficha como «mejora posible». Borra las ramas `tmp/IT-1021-M*` que sigan. Validación local con Docker; sin CI hasta «CI LIBRE».
