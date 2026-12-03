# CRM en pantalla (IT-061, parte 1; SPEC-CRM-001 §6.1)

Código: `aplicacion/src/app/crm/` y `bibliotecas/nucleo/crm/` (`@nucleo/crm`). Aún sin conectar: la parte 2 lo cuelga de rutas, menú, inicio, ficha y cotizaciones, detrás de la bandera `crm`.

- **Servicio** `CrmServicio`: las 13 rutas de `/api/v1/crm`; escrituras con `Idempotency-Key`. `PendientesCrmServicio`: número del menú (`contador`), `hayFuentes`, `refrescar()`, `iniciar()` (cada 5 min con la ventana visible) y `detener()`.
- **Pantallas** (`rutas.ts`: `HIJAS_CRM`, `SUBSECCIONES_CRM`): `Tareas` (data `alcance: 'mias'|'equipo'`), `Cotizaciones`, `Indicadores`.
- **Componentes para montar fuera**: `SeguimientoDelTercero` (`terceroId`, `terceroNombre`, salida `registrado`), `MisPendientes` (salida `abrirTarea`), `PanelDeRegistro` y `PanelDeTarea` (se abren con `SuperposicionServicio.abrirPanel`).
- **Reglas**: la situación y los contadores los da el servidor. Respuesta perdida: `EnvioCongelado` (misma clave). 409: se vuelve a leer y se conserva lo escrito. El texto no va al navegador ni a la dirección. Un estado vacío necesita acción: sin permiso de escribir se usa un párrafo.
- **Trampas**: las plantillas `let-x` son `any` (usar métodos tipados); `ui-segmentado` admite 2 a 4 opciones; el botón de cerrar del panel se llama «Cerrar» (en pruebas usar `[data-cerrar]`).
