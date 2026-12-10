# Control horario silencioso del coordinador

Orden de Ortega, 2026-12-09. Vigente en toda sesión de coordinador, relevo y cierre. Complementa MP-OIR (`docs/politica-mp-oir.md`): ningún agente queda sin trabajo por esperar CI.

## Qué es
Una tarea recurrente **cada hora** (`CronCreate`, cron `17 * * * *`) que **verifica y actúa sin escribir informe ni mensaje a Ortega**. Ortega pide el resumen cuando lo necesita.

## Cómo se crea
- El coordinador la crea **al iniciar su sesión o recibir un relevo**, si `CronList` no la muestra.
- La tarea vive solo dentro de su sesión (se pierde al cerrarla, relevar o salir): por eso se recrea en cada relevo y se anota en la nota de relevo de `docs/CHECKPOINT.md`.
- Prompt estándar:

> Control silencioso del coordinador (MP-OIR), cada hora. NO escribas informe ni mensaje a Ortega (solo lo urgente: un fallo que bloquee o una decisión suya). Verifica: agentes activos, uptime y RAM (tope: carga ≤6 y ≥2 GB libres); PR abiertos y su CI (fusionar solo con Linux y Windows en verde, verificado con gh pr view y estado MERGED; marcar listos los borradores con Linux verde; abrir el PR de la siguiente rama lista, de uno en uno, tope 2 backends en CI, actualizada con main); si un programador está libre y la infraestructura lo permite, lanzar la siguiente ficha que no choque o escribirla (docs/propuestas/anticipacion-de-fichas.md); nunca dejar el equipo sin agentes por esperar CI. Registra en docs/CHECKPOINT.md solo cambios de estado reales, en pocas líneas. Si no hay nada que hacer, no escribas nada. No tocar el angular.json si Ortega tiene cambios sin confirmar en él.

## Qué verifica cada vuelta
1. **Capacidad:** agentes activos, carga (`uptime`) y RAM libre. Tope: carga ≤ 6 y ≥ 2 GB libres.
2. **PR y CI:** fusiona solo con Linux y Windows en verde (se comprueba con `gh pr view`, no con un guion); marca listos los borradores con Linux verde (Windows corre al marcarlos, DEC-109); abre el siguiente PR de la cadena, de uno en uno (tope 2 backends en CI), con la rama actualizada con `main`.
3. **Trabajo:** si un programador está libre y la infraestructura lo permite, le lanza la siguiente ficha que no choque, o la escribe (siempre una ficha lista por programador; ver `docs/propuestas/anticipacion-de-fichas.md`).
4. **Registro:** solo cambios reales de estado (fusiones, entregas, veredictos) al checkpoint, en pocas líneas.

## Qué NO hace
- No escribe a Ortega salvo un fallo que bloquea o una decisión suya.
- No lanza trabajo que choque con archivos reservados ni con la capacidad medida.
- No toca el `angular.json` de la raíz si Ortega tiene cambios sin confirmar en él.
