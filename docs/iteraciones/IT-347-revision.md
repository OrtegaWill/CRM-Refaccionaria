# IT-347 — Revisión (dinero y sesión, DEC-170; cubre la acotada)

**Veredicto: PASA.** Commits 7f80be4c y 3081c02c contra la ficha, H1 y H2 de
`docs/hallazgos/2026-12-05-sesion-vencida.md`, SPEC-POS-001 §5.1 y SPEC-CORE-002.

- **Exclusividad:** PASA. Los 6 archivos del cambio están en la reserva (sesion.servicio, sesion.interceptor, diario-de-envios, sus spec y la ficha).
- **H1, dueño por identificador:** PASA. `diario-de-envios.ts:248` compara `usuarioId` del servidor cuando la entrada y la sesión lo tienen; si no, texto sin mayúsculas. Acentos: `toLowerCase` no los quita y el servidor (`as_ci`) los distingue, así que «jose» y «josé» siguen separados. Renombrado y nombre reutilizado: cubiertos por prueba.
- **Formato anterior:** PASA. La entrada guardada no cambia de forma; el `.duenos` dañado o ausente se ignora y queda el texto (prueba «una entrada guardada antes… se conserva»).
- **H2, 401 tardío:** PASA. `sesion.interceptor.ts` toma `generacion()` (la `epoca`, que sube en `cerrarLocal` y `revocarTerminal`, no en `vencer` ni `reautenticar`). Dinero: un 401 significa que el servidor no aplicó la operación; devolverlo sin repetir no da por fallida una operación aplicada, y la entrada del diario no se toca.
- **Pruebas filtradas** (diario-de-envios, sesion.servicio, venta-mostrador, turno-actual; candado `angular.lock`): 4 archivos en verde.
- **Mutaciones (3/3 detectadas):** M1 ignorar el identificador del servidor → 3 fallan; M2 comparar texto exacto → 1 falla; M3 quitar las dos comprobaciones de `deOtraSesion` → 1 falla.
- **Observación (no bloquea):** `sesion.interceptor.ts:114`, la parte `|| deOtraSesion()` no la exige ninguna prueba: con el cierre a media renovación, `renovar` ya devuelve CANCELADO. Es defensa redundante.
- **Observación (no bloquea, límite conocido):** `diario-de-envios.ts:248`, una entrada con `duenoId` se reconoce por texto si no hay persona en la sesión; con sesión activa siempre la hay (`iniciar` la fija y no hay restauración tras recargar).
- **Pendiente fuera de reserva:** la línea de `LEEME.md` sobre `.duenos` y H3, como dice la ficha.
- **Secretos y datos reales:** ninguno. Batería completa: la CI.
- Limpieza: sin procesos ni contenedores propios.
