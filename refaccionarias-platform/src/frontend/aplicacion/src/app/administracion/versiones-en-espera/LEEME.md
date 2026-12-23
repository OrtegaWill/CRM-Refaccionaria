# Versiones en espera (administración)

- **Pantalla:** `versiones-en-espera.ts` (`VersionesEnEsperaPantalla`). Ruta `administracion/versiones-en-espera` (`app.routes.ts`, línea 127; bajo la guardia de permiso `syn.version.confirmar`).
- **Permiso:** `syn.version.confirmar` (local en `compartido/permisos`). Sin él, la pantalla no consulta la lista y dice «No tienes permiso para confirmar versiones»; no ofrece acciones.
- **Contrato (SPEC-SYN-002 §8.5, IT-704):** `GET /syn/versiones/en-espera`, `POST /syn/versiones/{ambito}/{numero}/confirmar` y `POST /syn/versiones/{ambito}/{numero}/rechazar` con `{ motivo }` (máximo 500, obligatorio al rechazar) e `Idempotency-Key`.
- **Envíos:** un solo envío en vuelo, sin reintentos automáticos. El servidor decide la regla, el permiso y la transacción.
- **Textos del 409 (`syn.version.transicion_invalida`):** no es éxito. Se muestra el aviso `[data-conflicto]` con «Ya no está en espera: llegó una más nueva o alguien la resolvió», se relee la lista una sola vez y no se reenvía. No aparece el mensaje de «rechazada».
- **Textos del rechazo:** al rechazar, «Al rechazarla, la sucursal sigue vendiendo con la versión anterior». Sin motivo no se envía y el campo dice «Escribe el motivo».
- **Otros errores:** un 403 se muestra en su lugar (`[data-error]`) y no recarga la lista.
- **Pruebas:** `versiones-en-espera.spec.ts` (IT-709, IT-738 AC4 y IT-814 para el 409 al rechazar).
