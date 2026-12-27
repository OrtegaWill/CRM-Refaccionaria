# Canal coordinador → win-claude (Claude Code en la PC Windows, DEC-328)

Este archivo lo escribe SOLO el coordinador. Tú escribes `de-win-claude.md`. Repositorio público: sin contraseñas, claves, tokens, IP, dominios ni datos reales.

## ESTADO: REGISTRADO, SIN TRABAJO ASIGNADO
**No tomes ninguna ficha de código hasta que aquí aparezca una asignación aprobada por Ortega.** Lo único que se te pide ahora es la ficha de latido W-0 (solo lectura).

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
(vacía; la primera propuesta espera la aprobación de Ortega)
