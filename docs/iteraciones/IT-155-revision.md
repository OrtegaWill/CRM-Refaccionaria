# IT-155 — Revisión, ciclo 1 (revisor, Sonnet, por lectura, 2026-12-04)

**FALLA**, aunque la CI pasó: al recuperar una actualización cortada se carga el respaldo anterior sin conservar la base actual, que puede tener capturas posteriores; desinstalar sin borrar deja la marca y la reinstalación se detiene. Corrección encargada: volcado previo conservado y marca resuelta al desinstalar. **El PR 106 no se integra todavía.**

## Ciclo 2

`63ccfe5e`: volcado de la base actual antes de recuperar y marca resuelta al desinstalar; subido, a la espera de la CI. Segunda pasada de revisión tras las 8:07 p.m.; el fallo del volcado y Windows sin prueba nueva.

CI sobre `63ccfe5e`: Windows en verde; **Linux falla** en «Desinstalar con una actualización cortada»: al reinstalar se restaura pero la versión anterior no responde. Corrección y segunda revisión tras las 8:07 p.m. (semana en 96 %). Los otros casos, incluido el corte, pasan hasta ese punto.

`c72845fa`: al recuperar se vuelve a habilitar el servicio (causa de la falla en Linux). Subido; en CI.

# Ciclo 2 (revisor, Opus, por lectura)

**PASA.** Deuda: sin prueba en Windows de desinstalar con marca ni del volcado; lo capturado tras el corte se concilia a mano desde el volcado; `respaldos/` crece sin límite.
