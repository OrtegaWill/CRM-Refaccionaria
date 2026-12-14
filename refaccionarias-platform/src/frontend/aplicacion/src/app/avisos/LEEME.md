# Avisos (pantalla) — IT-428, SPEC-CORE-003

- **Qué es:** campana en la barra superior (`CampanaDeAvisos`, dentro del cascarón con la bandera `core002`) y bandeja en panel lateral (`BandejaDeAvisos`).
- **Usa:** `@nucleo/avisos` (`AvisosServicio`, `ContadorDeAvisosServicio`) sobre `GET /core/avisos`, `GET /core/avisos/resumen`, `POST /core/avisos/{id}/leer`, `POST /core/avisos/leer-todos` (sesión, sin permiso propio; las `POST` con `Idempotency-Key`).
- **Contador:** lo da el servidor; se pide al abrir con sesión activa y en cada `NavigationEnd`, al marcar y al cerrar el panel. Sin empuje, sin sondeo.
- **Críticos:** «Marcar todos» no los marca (lo hace el servidor); la bandeja relee y avisa que quedan.
- **Enlace al origen:** `enlaces.ts`, token `RUTAS_DE_ENLACE` (tipo de enlace → ruta o `null`). Hoy: `crm.tarea` → `/seguimiento/tareas?id=` y `crm.oportunidad` → `/seguimiento/oportunidades?id=` (IT-634, AC-CRM-08). Cada uno exige bandera `crm`, módulo `crm` admitido en la PC y el permiso de su subsección; si no, o con un tipo desconocido, el aviso se ve sin enlace. Cada módulo emisor agrega el suyo (requiere tocar este archivo o proveer el token).
- **Trampas:** sin bandera propia (sigue a `core002`); 404 `core.no_existe` relee la lista; `releer` del panel refresca el contador, por eso hay hasta 3 `GET /resumen` al abrir un enlace.
