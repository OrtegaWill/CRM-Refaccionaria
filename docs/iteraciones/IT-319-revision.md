# IT-319 — Revisión acotada (2026-12-05)

**Veredicto: PASA.** Commits dab32e69, 7022bf42 y 229a6c80.

- **Reserva:** todo el cambio está en `app/cascaron/`, `app/crm/mis-pendientes.*`, `app/automotriz/ficha-parte.*` y la ficha.
- **Pendientes:** `cascaron.ts:180` y `crm/mis-pendientes.ts:113` leen la señal `debeCambiarContrasena`; al cambiar la contraseña se vuelven a pedir sin recargar (probado en ambos). Con contraseña vigente la señal es falsa y no se ocultan. Servidor y permisos sin cambio.
- **Ficha de parte:** `automotriz/ficha-parte.ts:222` agrupa los botones en un contenedor que baja de renglón.
- **Pruebas (con candado):** `app/cascaron/*`, mis pendientes y ficha de parte: 8 archivos, 162 de 162.
- **Mutaciones (3 de 3 mueren):** sin la guarda en el cascarón; sin la guarda en mis pendientes; `flex-wrap: nowrap`.
- **No verificado aquí:** el desborde real a 1280×720 (la prueba solo mira clase y estilo; la medida es del programador), los recorridos «automotriz» y «tienda», lint, build y la CI.
- **Observación fuera de alcance, no bloquea:** `crm/indicadores.ts:158` también pide pendientes sin mirar la señal si se entra directo a esa pantalla (visto por búsqueda, no reproducido).
