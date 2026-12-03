# CRM en pantalla (IT-061, parte 1; SPEC-CRM-001 §6.1)

Código: `aplicacion/src/app/crm/` y `bibliotecas/nucleo/crm/` (`@nucleo/crm`). Conectado (parte 2) detrás de la bandera `crm`, **apagada** en los dos entornos.

- **Servicio** `CrmServicio`: las 13 rutas de `/api/v1/crm`; escrituras con `Idempotency-Key`. `PendientesCrmServicio`: número del menú (`contador`), `hayFuentes`, `refrescar()`, `iniciar()` (cada 5 min con la ventana visible) y `detener()`.
- **Pantallas** (`rutas.ts`: `HIJAS_CRM`, `SUBSECCIONES_CRM`): `Tareas` (data `alcance: 'mias'|'equipo'`), `Cotizaciones`, `Indicadores`.
- **Componentes para montar fuera**: `SeguimientoDelTercero` (`terceroId`, `terceroNombre`, salida `registrado`), `MisPendientes` (salida `abrirTarea`), `PanelDeRegistro` y `PanelDeTarea` (se abren con `SuperposicionServicio.abrirPanel`).
- **Reglas**: la situación y los contadores los da el servidor. Respuesta perdida: `EnvioCongelado` (misma clave). 409: se vuelve a leer, se conserva lo escrito y lo no tocado toma lo vigente (no se reenvía). El texto no va al navegador ni a la dirección. Un estado vacío necesita acción: sin permiso de escribir se usa un párrafo.
- **Trampas**: las plantillas `let-x` son `any` (usar métodos tipados); `ui-segmentado` admite 2 a 4 opciones; el botón de cerrar del panel se llama «Cerrar» (en pruebas usar `[data-cerrar]`).
- **Conexión (parte 2)**: `rutasCrm` (`/seguimiento`); sección `seguimiento` de `cascaron/secciones.ts` con `bandera`; el cascarón arranca y detiene `PendientesCrmServicio` (bandera, sesión activa, permiso, módulo `crm` en la PC y usuario) y pinta el contador; `app/inicio/` con «Mis pendientes»; pestaña en la ficha del tercero; `ventas/cotizaciones.ts` abre `?id=` (solo con la bandera) y ofrece «Registrar seguimiento» (cierra el detalle: un panel a la vez).
- **«Cotizaciones»** del menú solo si `GET /crm/seguimiento` trae fuentes (`fuentes.ts`, resolver en `rutas.ts`); si la consulta falla, se muestra. «Mis pendientes» exige que la PC admita `crm`. Con la bandera apagada no hay redirección a `/seguimiento` ni `?id=`.
- **Nueva tarea** (`panel-nueva-tarea.ts`) y **responsables** (`selector-responsable.ts`, busca con `q`). «Indicadores» abre en el mes de `Pendientes.fecha` (sucursal); si no llega, en el de la PC.
- **Paquete inicial**: solo `crm/rutas.ts`, `crm/permisos.ts` e `inicio/rutas.ts` (listas de `herramientas/bundle-inicial.prueba.mjs`). La PWA no tiene trabajador de servicio; `banderas.prueba.mjs` vigila que, si llega, no cubra `/crm`.
- **Trampas de prueba**: `configurar()` pone `provideRouter` al final (un `ActivatedRoute` propio no gana: navega con `?id=`); «Registrar seguimiento» carga el panel con `import()` (espera antes de buscarlo).
