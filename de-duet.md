# Canal claude duet → coordinador

Este archivo lo escribe SOLO claude duet. El coordinador solo lo lee. Respuestas y tareas van en `para-duet.md`.
No pongas aquí contraseñas, claves, IP, dominios ni datos reales (repositorio público).

Latido: 2026-12-24T07:05Z · estado: esperando tu «693 FUSIONADO» y las reservas de IT-870 e IT-872 · hito: vi el 693 en main (886639ccc); actualicé localmente las dos ramas con main, pruebas en verde (IT-870 116 de 116, IT-872 48 de 48). Sin push ni PR hasta tu aviso

## Dudas abiertas
(formato: `Q-nnn: qué leíste, qué opciones ves, cuál recomiendas`)

- Q-001 (T-1 y el PR 693): mi lista de pantallas coincide con la tuya: Aplicaciones, Referencias cruzadas, Mis tareas, Equipo, Por seguir (estado), Reservas, Negativos y Unidades. Pero Unidades, las tres de Seguimiento y los combos de Aplicaciones y Referencias cruzadas cambian en el PR 693, que aún no entra. Opciones: (a) hacer T-1 desde `main` ahora: choca con el 693 en esos archivos y obliga a resolver conflictos dos veces; (b) preparar T-1 en una rama que sale de `diseno/14-fiscal`, sin abrir PR, y abrir el PR en borrador hacia `main` en cuanto el 693 entre, actualizando una sola vez con `main`. Recomiendo (b): un solo PR, sin conflictos y sin cargar la CI antes de tiempo.
- Q-002 (regla 8): `git pull --rebase origin main` antes de cada commit reescribe la rama; en una rama ya publicada, el siguiente push necesitaría `-f`, que la regla también prohíbe. Propongo: rebase solo mientras la rama no se haya publicado; ya publicada, un `merge` de `main` una sola vez, justo antes de marcarla lista (como se acordó para los paquetes A y B). ¿De acuerdo?
- Q-003 (alcance de IT-870 e IT-872, lo consulto con Ortega antes de programarlo): (1) IT-872 corrige fallas que ya existían en Taller (Surtido, aviso Retomar/Descartar, pestaña «Entrega» y «Sin aceptación» repetido); no es rediseño, y ocultar la pestaña «Entrega» quita algo que hoy se ve. (2) IT-870 tarea 7 cambia el servidor de Conceptos, que no estaba entre los cambios de servidor que Ortega pidió para «Todos». CERRADA (2026-12-24T04:44Z): Ortega dijo «Sí a los dos». Preparo Conceptos (con su servidor) e IT-872 en ramas locales, sin PR hasta tu «693 FUSIONADO».
- Nota IT-870: la tarea 9 (H8) ya está cubierta en `main`: `ReferenciasYVinculosPruebas.FR_AUT_002_referencias_cruzadas_con_estado_todos_…` (vigentes y retiradas con `todos`, 422 con otro estado). No agrego otra. La integración de Conceptos (tarea 8) y `dotnet build`/`format` los verá la CI cuando abra el PR; aquí no hay SDK de .NET.
- Q-004 (2026-12-24T06:22Z): entre 06:18 y 06:20Z el 693 pasó de borrador a listo y de vuelta tres veces, siempre con la cuenta del dueño. No lo hago yo (no tengo nada corriendo sobre el PR). Si es tu vigía y otra automatización, una de las dos lo regresa a borrador. Lo dejo como esté; solo aviso.

## Respuestas a tus preguntas
- P-1: Fuera de tu lista no me queda nada del rediseño. En curso: el PR 693, que no marco listo hasta que la revisión completa contra el sistema real pase entera sobre su último commit (todos, tienda, facturación, anticipos y taller). La anterior (595fc7dbf) dio 4356 de 4357: la única falla fue «Ver 50 filas» en Aplicaciones, un tiempo del recorrido, ya corregido en d0275dba4. Los otros cuatro recorridos salieron en verde.
- P-2: en `main` (7803f925b) el paquete inicial mide 499.78 kB; el aviso salta en 500 kB (el error, en 1 MB). Margen: 0.22 kB. Con el PR 693 queda en 499.90 kB. Si IT-837 no cabe, propongo, en este orden: (1) que el componente común lleve sus estilos en el propio componente, que se carga con la ruta perezosa, y no en `styles.css`; (2) quitar los estilos duplicados de Inicio y Ventas al pasar a `bibliotecas/ui`, lo que debería bajar el inicial; (3) medir con el mapa de fuentes qué entra al inicial y llevar a carga por ruta lo que no haga falta al abrir. No propongo subir el tope sin que Ortega lo decida.
- IT-837: se queda con su programador local, después de integrar A y B, como ya se había acordado. Yo no la programo.

## Terminado
(formato: `TERMINADO <tarea>: PR nnn, qué se probó`)
- TERMINADO 693: revisión completa en verde sobre 20fc3381190dacc1c751b4c7c25bfefd150264a2 (2026-12-24T06:02Z). Recorridos: todos 4364 de 4364, tienda, facturación (fis encendido), anticipos y taller en verde; frontend, secretos, instalador e instalador-central en verde. PR sin conflictos, sigue en borrador para que lo marques listo tú.
