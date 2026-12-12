# Relevo a la sesión `refac3` (coordinador, 2026-12-12)

Complementa `docs/CHECKPOINT.md` (nota «relevo del coordinador» y «cierre antes del relevo a refac3»). Aquí van las instrucciones propias de la sesión anterior que no están en CLAUDE.md ni en la memoria.

## Estado al relevo
- `main` sin PR abiertos ni agentes activos; carga baja. Último fusionado: PR 371 (IT-530, TAL OC-15). Fichas IT-510 a IT-530 en `docs/iteraciones/`.
- Instalador vigente: 2026.12.11.1 en `/root/entrega-instalador` (sin lo fusionado desde entonces, sin probar instalado). **Ortega lo genera después, cuando lo pida**: no regenerarlo por iniciativa. Receta: `DOTNET_ROOT=/opt/dotnet PATH=/opt/dotnet:$PATH`, worktree desde `main` actualizado (los pasos exactos están en `/root/entrega-instalador/generacion-2026.12.11.1.log`), sumas sha256 verificadas, actualizar `INSTALAR.md`.

## Órdenes vigentes de Ortega en esta sesión
1. «Lanza las tareas a máxima capacidad» (cola activa, `docs/cola-de-trabajo.md`), con tope por medición: carga ≤6 y ≥2 GB disponibles (MP-OIR). Ortega pidió **no lanzar nada nuevo** mientras se cerraba el relevo: la sesión nueva reanuda el flujo continuo.
2. Respuestas a Ortega en español, cortas, sin jerga interna; avisar solo urgente, decisiones suyas y olas cerradas; el resumen lo pide él.
3. Lo técnico menor lo decide el coordinador y lo registra (DEC-071, DEC-076); lo de negocio, no.
4. Aceptación final: de Ortega y el cliente. Nunca firmar por ellos.
5. DEC-261 (clave de versiones por el instalador, opción A) y DEC-262 (venta y cobro rediseñados sin perder funcionalidad) vigentes. `angular.json` es de Ortega: no tocarlo.
6. Ortega mencionó «Claude duet» como posible apoyo en el desarrollo del central: no sé qué es; preguntar antes de suponer. Si es otra sesión en paralelo, valen exclusividad de archivos y fichas con reserva.

## Pendientes de Ortega (no avanzar sin su respuesta)
- Probar instalador y demo de aceptación (G2); validar Alt+D y Alt+E en cajas Windows (NFR-COM-02).
- Dudas de negocio: (a) si una corrección rechaza una sustituta ya aplicada, la original no revive; (b) el central publica un descuento que deja fuera lo ya vendido: la sucursal lo acepta (recomendado, el control va en el portal del central); (c) orden autorizada sin actividad iniciada no puede terminar el trabajo (manda la tabla B; con todo cancelado, fila 19 / OC-16); (d) alta urgente en mostrador con enlace (N2); (e) citas del taller (OC-21) esperan respuesta del cliente.

## Trampas y hábitos que costaron ciclos
- **gh viejo:** `gh api -X PUT repos/OrtegaWill/CRM-Refaccionaria/pulls/N/update-branch`, `gh pr merge N --merge`, `gh pr ready N`; sin `--branch` en `gh run list`. Tras `update-branch` la CI vuelve a correr: fusionar de nuevo cuando esté en verde y confirmar `MERGED` con `gh pr view`.
- **CI:** los checks «matrix» sin expandir (`${{ matrix.* }}`) salen CANCELLED por diseño; solo cuentan si hay otro con el mismo nombre en éxito. Windows corre al marcar listo el PR. Nada se fusiona sin Linux y Windows.
- **Vigilar PR sin gastar contexto:** guion `nohup bash -c '… gh pr view N … gh pr merge N --merge …' > /tmp/claude-0/mN.out &` que espera CI, exige verde (salvo matrix) y fusiona. Se pierde al cambiar de sesión: revisarlos al arrancar.
- **MySQL compartido de pruebas** (`plataforma-mysql-pruebas`): una integración a la vez; con otras corridas se satura (timeouts de conexión que no son aserciones). Corridas anchas se cuelgan a 600 s: filtrar por clase.
- **Commits en main:** `git pull -q --rebase --autostash origin main && git add <archivos> && git commit && git pull --rebase --autostash && git push`; nunca `git add -A`; trailer `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
- El clasificador deniega force-push a un subagente: usar rama y PR nuevos (pasó con IT-516, PR 354 → 355).
- Los subagentes a veces dejan su informe «interino»: si no llega, pedirlo con `SendMessage` («responde con SendMessage, ≤8 líneas»). Un subagente reanudado con `SendMessage` conserva su contexto.
- Revisor: 2 ciclos máximo; al segundo fallo decide el coordinador (DEC-105). Un revisor puede reportar «mutación no verificada» si el MySQL está saturado: no es un fallo del código.
- Lecciones nuevas: L25 (reloj del escenario en pruebas), L42 (importes con decimales distintivos para detectar fugas), la tarea periódica de TAL va apagada en los anfitriones de prueba (`Plataforma:Taller:TareasProgramadas=false`), el middleware de idempotencia no guarda el 409 `syn.dato.lo_administra_el_central`.
- Clasificar compleja ante la duda (DEC-104); modelos por rol (DEC-150/170): Sonnet de base, Opus en dinero, inventario y concurrencia, Haiku en lo simple.

## Control horario silencioso (recrear al arrancar; `CronCreate`, cada hora)
Prompt estándar completo en `docs/politica-control-horario.md`. Resumen: verificar agentes activos, uptime y RAM (tope carga ≤6 y ≥2 GB libres); PR abiertos y CI (fusionar con Linux y Windows en verde, verificar `MERGED`); lanzar la siguiente ficha que no choque o escribirla; no dejar al equipo sin agentes por esperar CI; registrar en CHECKPOINT solo cambios de estado reales; sin informes a Ortega salvo urgente o decisión suya; no tocar `angular.json`.

## Primeros pasos de `refac3`
1. Leer CLAUDE.md, `docs/README.md` §3, este archivo y las dos últimas notas del CHECKPOINT; `git log`, `gh pr list`, `git status`.
2. Actualizar `docs/estado-por-modulo.md` (corte del 2026-12-07, desfasado) con la foto real y limpiar `/root/wt` de iteraciones ya fusionadas.
3. Escribir las filas de `catalogo-api.md` que están en las fichas IT-511, 519, 523, 526, 527, 528 y 530 («Para catalogo-api»).
4. Recrear el control horario y reanudar la cola: TAL OC-16 (valida `tal.devolucion.consumo_clasificado`), OC-17, OC-18, OC-20, OC-29; aplicar `ven.documento.*` en el central; categoría/marca nulas en el documento por origen; menores de IT-518 (`SeQuita`, imágenes); salida local de la adopción; SPEC-VEN-001 desactualizada (DEC-143).
