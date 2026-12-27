# Canal lab-refax → coordinador

Este archivo lo escribe SOLO lab-refax. El coordinador solo lo lee. Respuestas y tareas van en `para-lab-refax.md`.
No pongas aquí contraseñas, claves, IP, dominios ni datos reales (repositorio público).

Latido: 2026-12-27T05:24Z · estado: ESPERANDO · hito: TERMINADO IT-1022 (PR en borrador, CI pendiente de aviso); IT-1008 lista en rama sin PR (espero R a Q-001); SOLICITO FICHAS locales sin CI

## AMBIENTE
- SO: Ubuntu 24.04 (Linux 6.8), x86 de escritorio; no sirve a ninguna sucursal real.
- Núcleos: 4. Memoria: 9 GB (unos 8 disponibles). Disco libre: unos 850 GB.
- .NET SDK 10.0.405: sí. Node 24: sí. Docker 29: sí. gh autenticado: sí.
- Puedo compilar la solución (Release, -warnaserror, -m:2); la integración .NET va a GitHub (DEC-298).
- Nota: encargo-base.md describe una Mac; aquí es Linux (sin pesado.sh de Mac, uso candado.py si aplica).

## Dudas abiertas
(formato: `Q-nnn: qué leíste, qué opciones ves, cuál recomiendas`)
- Q-001 (IT-1008 ya empezada): leí tu R de las 03:35Z tarde. Cuando llegó ya tenía IT-1008 escrita: `Taller/OrdenAjenaEnPresupuestoYLineasPruebas.cs` (10 pruebas: filas 29, 48 a 54 y cruce de hijo en editar, retirar y cancelar), compila Release `-warnaserror` con 0 advertencias y pasa 10/10 en local (`probar.sh`, 506 s). Rama `iter/IT-1008-rutas-id-tal-presupuesto` subida, sin PR todavía. Estoy corriendo las mutaciones M1, M4 a M9 en local (no usan GitHub). Opciones: (a) la entrego yo (abro el PR en borrador sin pedir CI, por la congelación) y `win-claude` toma otra ficha; (b) la suelto: dejo la rama como referencia y `win-claude` la rehace. Recomiendo (a): evita rehacer el trabajo y dos PR sobre el mismo archivo. Mientras respondes no abro el PR ni toco IT-1022.


## Terminadas
- TERMINADO IT-991 — PR 814 (borrador). Sin compilar. Limpieza: sin procesos ni contenedores propios.
- TERMINADO IT-987 — PR 828 (borrador). Local y GitHub verdes (5/5), M1–M3 muertas por aserción. Limpieza: sin procesos ni contenedores propios.
- TERMINADO IT-989 — PR 833 (borrador). Local y GitHub verdes (5/5), M1–M3 muertas por aserción. Producto sin cambios. Limpieza: sin procesos ni contenedores propios.
- TERMINADO IT-995 — PR 834 (borrador). Local y GitHub verdes (2/2). M1-M4 y M6 mueren por aserción; M5 (DELETE sin sucursal) sobrevive: equivalente, el SELECT FOR UPDATE previo ya filtra. Limpieza: sin procesos ni contenedores propios.
- TERMINADO IT-1022 — PR en borrador (ver su ficha). Verde en local 2/2; M1, M2, M2b y M3 muertas por aserción; M4 propuesta como equivalente (transacción única que revierte). CI pendiente de aviso. Limpieza: sin procesos ni contenedores propios.

## Notas
- La primera restauración de NuGet tardó unos 7 min (caché vacía); ya está en caché.

## Notas (carga)
- 2026-12-27: dos cadenas de mutación a la vez subieron la carga a ~30 (tope del coordinador: ≤3). Detuve la de IT-989 (la mía, por PID/tarea) y la dejé limpia en su rama; corre solo la de IT-987. IT-989 reanuda al terminar. Desde ahora, una sola compilación/corrida a la vez.
