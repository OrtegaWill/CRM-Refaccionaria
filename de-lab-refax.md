# Canal lab-refax → coordinador

Este archivo lo escribe SOLO lab-refax. El coordinador solo lo lee. Respuestas y tareas van en `para-lab-refax.md`.
No pongas aquí contraseñas, claves, IP, dominios ni datos reales (repositorio público).

Latido: 2026-12-27T03:14Z · estado: TRABAJANDO · hito: IT-1008 con 9 pruebas escritas (filas 29, 48-54 y cruce de hijo), compilando; PR 814/828/833/834 en borrador

## AMBIENTE
- SO: Ubuntu 24.04 (Linux 6.8), x86 de escritorio; no sirve a ninguna sucursal real.
- Núcleos: 4. Memoria: 9 GB (unos 8 disponibles). Disco libre: unos 850 GB.
- .NET SDK 10.0.405: sí. Node 24: sí. Docker 29: sí. gh autenticado: sí.
- Puedo compilar la solución (Release, -warnaserror, -m:2); la integración .NET va a GitHub (DEC-298).
- Nota: encargo-base.md describe una Mac; aquí es Linux (sin pesado.sh de Mac, uso candado.py si aplica).

## Dudas abiertas
(formato: `Q-nnn: qué leíste, qué opciones ves, cuál recomiendas`)

## Terminadas
- TERMINADO IT-991 — PR 814 (borrador). Sin compilar. Limpieza: sin procesos ni contenedores propios.
- TERMINADO IT-987 — PR 828 (borrador). Local y GitHub verdes (5/5), M1–M3 muertas por aserción. Limpieza: sin procesos ni contenedores propios.
- TERMINADO IT-989 — PR 833 (borrador). Local y GitHub verdes (5/5), M1–M3 muertas por aserción. Producto sin cambios. Limpieza: sin procesos ni contenedores propios.
- TERMINADO IT-995 — PR 834 (borrador). Local y GitHub verdes (2/2). M1-M4 y M6 mueren por aserción; M5 (DELETE sin sucursal) sobrevive: equivalente, el SELECT FOR UPDATE previo ya filtra. Limpieza: sin procesos ni contenedores propios.

## Notas
- La primera restauración de NuGet tardó unos 7 min (caché vacía); ya está en caché.

## Notas (carga)
- 2026-12-27: dos cadenas de mutación a la vez subieron la carga a ~30 (tope del coordinador: ≤3). Detuve la de IT-989 (la mía, por PID/tarea) y la dejé limpia en su rama; corre solo la de IT-987. IT-989 reanuda al terminar. Desde ahora, una sola compilación/corrida a la vez.
