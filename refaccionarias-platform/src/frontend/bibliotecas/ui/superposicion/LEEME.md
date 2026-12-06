# Superposición (paneles y diálogos)

- **Ofrece:** `SuperposicionServicio` (`abrirPanel`, `abrirDialogo`, `cerrarTodo`, `bloquear`), `RefSuperposicion`
  (`cerrar`, `intentarCerrar`, `guardia`, `cerrada`) y `operacionEnDialogo` (se importa de
  `@ui/superposicion/operacion-en-dialogo`; no está en el barril `@ui`).
- **Usa:** CDK Dialog y Overlay. Nada de `nucleo` ni de la aplicación: la pregunta de cierre la pone la pantalla.
- **Diálogo que escribe:** quien abre pasa `releer`; el contenido llama a `operacionEnDialogo` en su constructor y manda
  cada escritura y reintento por `enviar` (regla en `docs/iteraciones/IT-365.md`).
- **Trampas:** `releer` se llama en todo cierre, incluso sin haber enviado nada, y puede llegar con la pantalla ya
  destruida; `cerrarTodo` la anula. `operacionEnDialogo` fija `ref.guardia`: no la reemplaces después. En las pruebas,
  jsdom necesita `offsetWidth` simulado para el foco.
