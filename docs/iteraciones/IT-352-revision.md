# IT-352 — Revisión (inventario, DEC-170; cubre la acotada)

Commit revisado: `df6b2381`. Veredicto: **PASA**.

- **Exclusividad:** PASA. Toca `compra-detalle.ts`, `devolucion-formulario.ts`, `correccion-devolucion.spec.ts` y la ficha. No existe `devolucion-formulario.spec.ts`: la prueba del formulario de devolución vive en `correccion-devolucion.spec.ts`, el archivo que señala el hallazgo CP-1.
- **CP-1:** PASA. `devolucion-formulario.ts:283` llama a `op.recuperar(compra.id)` al abrir. `sinResolver` (`:252`) deshabilita el envío mientras consulta y mientras quede una devolución «desconocido» (`:203`, `:319`). Debajo, `OperacionConDiario.enviar` también la frena con `bloqueaA`.
- **Caminos de duplicado revisados:** Esc o Cancelar con «Salir y descartar» y reabrir: la entrada queda en el diario de la pestaña y se consulta. Recargar: misma ruta. Otra pestaña viva: queda en `otra-pestana` y se bloquea. Una consulta que falla queda «desconocido» y se bloquea. Un 404 mientras el envío sigue en el aire queda «desconocido» (`sonda-de-clave.ts:129`, `enElAire`). Doble pulsación: `enviar` ocupa la fase de inmediato.
- **Sin bloqueo permanente:** «Consultar si ya se registró» (`consultarRecuperadas`) resuelve un «desconocido». Con «sí» o «no», la entrada se borra del diario y la siguiente devolución queda libre; la prueba del 404 deja el envío habilitado.
- **CP-2:** PASA. `compra-detalle.ts:909` pasa `conCorrecciones(...)`. La prueba muestra 4 y 1 con la correctiva.
- **Pruebas filtradas** (`correccion-devolucion.spec.ts` y `compra-detalle.spec.ts`, en copia propia y con candado): 67/67.
- **Mutaciones:**
  - M2 (`comprobando = signal(false)`): muere. Falla la prueba CP-1 de la red.
  - M3 (devolución sin `conCorrecciones`): muere. Falla CP-2; el sed también tocó la corrección y falla H3.
  - M1 (quitar `|| this.sinResolver()` del guardia de `devolver`): sobrevive. Ese guardia es redundante: `op.bloqueaA` frena el envío tras la consulta, y mientras se consulta el botón está deshabilitado, lo que impide el envío implícito del formulario. Ningún camino del usuario queda abierto.
- **Observación (no bloquea):** falta una prueba que envíe el formulario durante la consulta y vea que no sale un `POST`. El detalle puede mostrar un aviso viejo, como ya dice la ficha.
- **Seguridad y datos:** el diario sigue guardando solo identificadores. No hay secretos ni datos reales. No hay cambios de servidor ni de firmas.
- **CI:** la batería completa queda para la CI.

Limpieza: sin procesos ni contenedores propios.
