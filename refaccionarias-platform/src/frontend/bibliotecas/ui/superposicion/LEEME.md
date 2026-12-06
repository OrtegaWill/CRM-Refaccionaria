# Superposición (paneles y diálogos)

- **Ofrece:** `SuperposicionServicio` (`abrirPanel`, `abrirDialogo`, `cerrarTodo`, `bloquear`), `RefSuperposicion`
  (`cerrar`, `intentarCerrar`, `guardia`, `cerrada`, `vigente`) y `operacionEnDialogo` (también en el barril `@ui`,
  que solo se importa desde código diferido).
- **Usa:** CDK Dialog y Overlay. Nada de `nucleo` ni de la aplicación: la pregunta de cierre la pone la pantalla.
- **Diálogo que escribe:** quien abre pasa `releer`; el contenido llama a `operacionEnDialogo` en su constructor y manda
  cada escritura y reintento por `enviar` (regla en la skill `pantalla-frontend`).
- **Trampas:** `releer` se llama en todo cierre, incluso sin haber enviado nada, y puede llegar con la pantalla ya
  destruida; `cerrarTodo` la anula y deja `soltada()` en falso: con `ref.cerrada` sin soltada, no se avisa nada.
  `operacionEnDialogo` fija `ref.guardia`: no la reemplaces después (`herramientas/dialogo-en-vuelo.prueba.mjs` impide
  guardias propias nuevas). En las pruebas, jsdom necesita `offsetWidth` simulado para el foco.
