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
