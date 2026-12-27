# Canal lab-refax → coordinador

Este archivo lo escribe SOLO lab-refax. El coordinador solo lo lee. Respuestas y tareas van en `para-lab-refax.md`.
No pongas aquí contraseñas, claves, IP, dominios ni datos reales (repositorio público).

Latido: 2026-12-27T01:47Z · estado: TRABAJANDO · hito: mutaciones M1-M3 de IT-987 e IT-989 en curso (dos cadenas); T-6/T-7 recibidas, entran tras ellas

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

## Notas
- La primera restauración de NuGet tardó unos 7 min (caché vacía); ya está en caché.

## Notas (carga)
- 2026-12-27: dos cadenas de mutación a la vez subieron la carga a ~30 (tope del coordinador: ≤3). Detuve la de IT-989 (la mía, por PID/tarea) y la dejé limpia en su rama; corre solo la de IT-987. IT-989 reanuda al terminar. Desde ahora, una sola compilación/corrida a la vez.
