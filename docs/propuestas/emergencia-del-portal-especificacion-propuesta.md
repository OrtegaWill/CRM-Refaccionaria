# Especificación propuesta: pantalla y rutas de emergencia del portal (IT-679)

Estado: **propuesta redactada el 2026-12-15**. Ortega aprobó que se escribiera (2026-12-15); el texto aún no está aprobado ni
incorporado a SPEC-SYN-005. No se programa hasta resolver N1 (y las demás dudas del §5 que apliquen). Cambia SPEC-SYN-005 y
SPEC-SYN-003 (DEC-032). Redactado por un agente de planeación a partir de lectura del repositorio; lo marcado «no verifiqué» al
final debe comprobarse antes de aprobar.

## Especificación propuesta: pantalla y rutas de emergencia del portal (IT-679 / US-SYN-021)
Solo leí archivos. No escribí ni compilé nada.

**Lo más importante.** Hoy el servidor puede abrir una emergencia, pero la sucursal no tiene forma de volver a vender. La orden `suspenderVenta` deja una fila «activa» en `syn_emergencia_local` (EmergenciaEnLaSucursal.cs:52). Esa tabla solo admite «Leer» e «Insertar» (TablasDeSincronizacion.cs:27) y su CHECK solo acepta `ventaSuspendida` (syn/0018_emergencia.sql:62). No hay orden ni comando que levante la suspensión. Si se publica la ruta «abrir» antes de los pasos 6 y 7 de la conciliación (SPEC-SYN-005 §11), la sucursal queda sin vender para siempre. Esto se lo tiene que decidir Ortega (duda N1).

### 1. Qué existe y qué falta
**Existe (central):**
- `AbrirEmergencia` (EmergenciaEnElCentral.cs:40-122). Valida el motivo (≤ 500), sucursal enlazada (404), parámetro `syn.emergencia.minutos_sin_latido` (422 `no_configurada`), emergencia ya abierta (409 `activa`) y latido reciente (409 `sucursal_en_linea`). En una transacción crea la época, la orden `suspenderVenta` (l.101) y la bitácora «emergencia/abrir». No comprueba permiso ni segundo factor: lo deja a la ruta (l.38).
- `ConsultarEmergencias.PorSucursalAsync` y `UnaAsync` (l.129-162). Filtran por empresa y organización, pero no por las sucursales permitidas. El detalle no trae `cerrada_por` ni `resultado_verificacion`, y no hay pasos de conciliación.
- Permisos declarados: `syn.emergencia.activar` (DeclaracionSincronizacion.cs:69-72; roles Administrador de empresa y Gerente, alcance de sucursal) y `syn.emergencia.operar` (l.73-76). Ojo: `syn.estado.consultar` exige alcance de empresa (l.64-68), así que un gerente de una sola sucursal no podría usar `GET /syn/emergencia` como lo pide SPEC-SYN-005 §5.
- Tablas: `syn_emergencia`, con una sola abierta por sucursal mediante `uq_syn_emergencia_sucursal_abierta` (syn/0018:27-29); `core_credencial_central`; `core_sesion_emergencia` (core/0027).
- Credencial: `AdministrarCredencialDeEmergencia.DarDeAltaAsync` y `DarDeBajaAsync` (CredencialYSesionDeEmergencia.cs:55-170). Exigen `activar` en la sucursal (l.74) y la baja cierra las sesiones. No hay consulta para listar credenciales.
- Rutas de la PC, no del portal: `/api/v1/syn/emergencia/sesion/desafio` (RutasDeEmergenciaCentral.cs:29) y `/sesion` (Core.Api/Emergencia/RutasDeSesionDeEmergencia.cs:37). Están en un grupo sin la sesión del portal (AnfitrionCentral.cs:142-144).
- La orden `suspenderVenta` no vence mientras la emergencia está en `emergencia` o `conciliando` (CambiosYOrdenesEnElCentral.cs:310-324), y el portal no la deja cancelar (PcsYOrdenesDelPortal.cs:179).
- Cuando la emergencia pasa a `conciliando`, ya no se aceptan desafíos ni sesiones nuevas de emergencia (IdentidadDeEmergencia.cs:10).

**Falta para que el portal la opere:**
- (a) Rutas bajo `/api/v1/portal`. Solo ese grupo pide cookie, marca y segundo factor reciente (AnfitrionCentral.cs:135-139; RutasDelPortal.cs:128-141).
- (b) Un caso de uso «pedir cierre» (`emergencia` → `conciliando`). No existe y además necesita permiso de Actualizar sobre `syn_emergencia`.
- (c) Consulta de credenciales por sucursal.
- (d) Filtrar las consultas por `sucursalesPermitidas`.
- (e) Reabrir la venta en la sucursal (orden nueva o paso 5 de la conciliación) y la tabla `syn_emergencia_paso`. Ninguna existe.
- (f) La pantalla.

«Suspender venta» no necesita ruta propia: nace al abrir. Al portal le basta mostrar el estado de esa orden.

### 2. Texto de la especificación (enmienda)
**Dónde va.** Propongo una enmienda a **SPEC-SYN-005** («§5 bis. Portal»), con una fila de referencia en SPEC-SYN-003 §6 y en su lista de acciones delicadas (§8.3), y quitando de §2 la frase «el modo emergencia espera su ADR-015».

Motivo: las reglas, los estados, los errores, US-SYN-021 y AC-V2-34/35 ya están en SYN-005. SYN-003 solo aporta las reglas del canal del portal (cookie, marca, 404 por alcance, 202). Además hay que corregir la ruta base de SYN-005 §5 (`/syn/emergencia`), porque ahí no aplica la sesión del portal. Nota aparte: SPEC-SYN-003 dice «Aprobada» en su encabezado y «Pendiente» en §13; hay que aclararlo.

**Historias**
- US-SYN-021 (pasa de propuesta a definitiva): abrir, ver y pedir cierre desde el portal, con segundo factor.
- US-SYN-024 (nueva): «Como gerente quiero dar de alta y de baja las credenciales de emergencia de mi sucursal».
- Ambas complejas (DEC-104).

**Rutas** (base `/api/v1/portal`; la sucursal se cruza con el alcance; algo ajeno responde 404 `core.no_existe`; visible sin permiso, 403):

| Operación | Ruta | Permiso | Segundo factor reciente |
|---|---|---|---|
| Estado por sucursal | `GET /emergencias` → `{ elementos:[{ sucursalId, nombre, estado, emergenciaId?, epoca?, abiertaEn?, ultimoLatidoEn, ordenSuspender:{estado, entregadaEn}? }] }` | `activar` **o** `syn.estado.consultar` (duda N6) | No |
| Detalle | `GET /emergencias/{id}` (agrega motivo, abierta por/en, último latido visto, cerrada por/en, resultado de la verificación y `pasos[]`, vacío hasta que exista `syn_emergencia_paso`) | Igual que el estado | No |
| Abrir | `POST /sucursales/{id}/emergencia` `{ motivo }` → 201 | `syn.emergencia.activar` | Sí |
| Pedir cierre | `POST /emergencias/{id}/cerrar` `{ motivo? }` → 202 | `syn.emergencia.activar` | Sí |
| Credenciales | `GET /sucursales/{id}/credenciales-emergencia` (usuario, estado, alta en/por; nunca el resumen) | `syn.emergencia.activar` | No |
| Alta o cambio | `PUT /sucursales/{id}/credenciales-emergencia/{usuarioId}` `{ contrasena }` | `syn.emergencia.activar` | Sí |
| Baja | `DELETE …/{usuarioId}` | `syn.emergencia.activar` | No (protege, igual que suspender una PC) |

**Estados y transiciones**
- `normal` → `emergencia`: con «abrir».
- `emergencia` → `conciliando`: con «pedir cierre».
- `conciliando` → `cerrada`: solo por el paso 5 automático de la conciliación, sin ruta.
- Diferencia en la verificación: se queda en `conciliando`, con el resultado escrito y en la cola de revisión.
- Cualquier otro cambio responde 409 `syn.emergencia.transicion_invalida` (código nuevo).

**Idempotencia.** Las rutas del portal no leen `Idempotency-Key` (pcs-y-ordenes.servicio.ts:25), así que se resuelve por estado:
- Abrir dos veces: 409 `activa`, sin crear una segunda.
- Pedir cierre sobre una emergencia ya en `conciliando`: el mismo 202, sin una segunda línea de bitácora.
- Dos cierres a la vez: uno bloquea la fila (`FOR UPDATE`); los dos reciben 202 y hay una sola transición.
- Baja de una credencial ya dada de baja: 200 sin cambio (así se comporta hoy).

**Errores.** Los de SYN-005 §5 y `AbrirEmergencia`, más los del portal: 403 `portal.sesion.confirmar`, 403 de marca y 401 `portal.sesion.requerida`. A eso se suma el 409 `transicion_invalida`.

**Bitácora** del central:
- emergencia/abrir (ya existe);
- emergencia/pedirCierre `{ estadoAnterior, motivo }`;
- credencial alta y baja (ya existen, sin el resumen).
Todas con el usuario del portal.

**Sucursal desconectada**
- Abrir exige que la sucursal no llame. Por eso la orden queda «pendiente de que la sucursal se conecte» y se muestra así, sin plazo.
- Pedir cierre con la sucursal desconectada pasa a `conciliando`: se dejan de aceptar sesiones de emergencia y la conciliación espera a que la sucursal llame (ADR-015 9.2).
- Lo que ve el cajero mientras tanto es la duda N2.

**Criterios de aceptación**
- CP-SYN-120: con la sesión sin segundo factor reciente, abrir responde 403 `portal.sesion.confirmar` y no se crea fila.
- CP-SYN-121: un gerente de S1 que abre la emergencia de S2 recibe 404; uno de otra organización también recibe 404.
- CP-SYN-122: abrir correcto da 201; existen la orden `suspenderVenta` pendiente y la bitácora con el usuario del portal.
- CP-SYN-123: AC-V2-34 y AC-V2-35 a través de la ruta del portal.
- CP-SYN-124: pedir cierre dos veces (también en paralelo) da una transición y una sola bitácora.
- CP-SYN-125: después de pedir cierre, el desafío de emergencia responde 403 y el token vigente responde 401.
- CP-SYN-126: pedir cierre sobre una emergencia `cerrada` responde 409 `transicion_invalida`.
- CP-SYN-127: ninguna respuesta de credenciales incluye el resumen.
- CP-SYN-128: la baja de una credencial cierra la sesión de emergencia abierta.
- CP-SYN-129: la lista solo muestra sucursales permitidas, incluso con `syn.estado.consultar`.

**Pruebas negativas y mutaciones que deben morir:** quitar la confirmación reciente; tomar la empresa del cuerpo de la petición; quitar el `FOR UPDATE` del cierre; devolver el resumen de la credencial; listar sucursales fuera del alcance; aceptar cerrar desde `cerrada`. Cada ruta debe tener su prueba con dos organizaciones (SPEC-SYN-003 §8.5.3).

### 3. Pantalla «Emergencia» (portal; distribución «CORE y administración», diseno-interfaz.md §6)
**Lista**
- Una fila por sucursal: nombre, insignia de estado con texto (Normal, En emergencia en `--danger`, Conciliando, Cerrada), último latido con su hora, época y abierta en.
- Estado de la venta en la sucursal: «suspensión pendiente de que la sucursal se conecte» o «venta suspendida» con la hora.

**Acciones**
- «Abrir emergencia»: diálogo con motivo obligatorio (contador hasta 500) y el texto «La sucursal dejará de vender en cuanto se conecte; solo se podrá vender de contado desde las PCs autorizadas». Luego el interceptor repite el segundo factor.
- «Pedir cierre»: diálogo de confirmación, porque no se puede deshacer (§5 Confirmación).
- Si no se repite el segundo factor: «No se abrió la emergencia: no se repitió el segundo factor.» (mismo patrón que IT-678).

**Detalle** (panel lateral): los datos de §2 y los pasos 1 a 5, o «aún no disponible».

**Pestaña «Credenciales»**: tabla, «Dar de alta o cambiar» (contraseña con la regla del portal y los errores por campo de 422) y «Dar de baja».

**Mensajes** (en `portal.mensajes.ts`, nunca técnicos):
- `sucursal_en_linea`: «La sucursal se conectó hace poco; revise su servidor antes de abrir.»
- `no_configurada`: «Falta capturar los minutos sin conexión para permitir la emergencia.»
- `activa`: «Ya hay una emergencia abierta» (y se vuelve a leer la lista).
- Red o 5xx: «No se confirmó si se hizo» (y se vuelve a leer).

**Teclado y accesibilidad**
- Sin teclas F propias (las F son del POS, §7). Tab y Enter en botones nativos; Esc cierra los diálogos; el foco queda atrapado y se devuelve al cerrar.
- Avisos en `aria-live="polite"`; los errores, en `role="alert"` y con el foco en el aviso.
- Tablas con encabezados; objetivos táctiles de 44 px para uso desde el teléfono (SPEC-SYN-003 §11); ningún estado se comunica solo con color.

### 4. Fichas (servidor primero)
Reservas disjuntas de IT-680 (AplicacionEnElCentral.cs, TopeDeFilasPruebas.cs), de IT-682 (LineaBaseDeTipoDeUnidadPruebas.cs) y de IT-678, ya fusionada.

1. **IT-679a: consultas y credenciales en el portal (compleja, seguridad).**
 - Archivos: `Sincronizacion.Api/RutasDeEmergenciaDelPortal.cs` (nuevo); una línea en `RutasDelPortalDeSincronizacion.cs`; filtro por sucursales permitidas y datos del detalle en `EmergenciaEnElCentral.cs` (sección `ConsultarEmergencias`); listar en `Core.Aplicacion/Emergencia/CredencialYSesionDeEmergencia.cs`.
 - Las rutas de credenciales viven en `Core.Api/Emergencia/RutasDeCredencialDeEmergenciaDelPortal.cs` (nuevo), mapeado en `AnfitrionCentral.cs`.
 - Pruebas nuevas en `Pruebas/Integracion/Sincronizacion/Central/EmergenciaEnElPortalPruebas.cs`; actualizar `catalogo-api.md`.
2. **IT-679b: abrir y pedir cierre (compleja).** Mismos archivos de rutas que 679a, así que va en serie después de ella. Más: el caso `PedirCierreDeEmergencia` en `EmergenciaEnElCentral.cs`, «Actualizar» en `TablasDeSincronizacion.cs:26`, `CuentasDeSincronizacion.cs`, el código nuevo en `ErroresSincronizacion.cs` y `EmergenciaPruebas.cs`. Su publicación depende de N1.
3. **IT-679c: pantalla (compleja, seguridad).**
 - Archivos: `bibliotecas/portal/pantallas/emergencia{.ts,.spec.ts}`, `emergencia.servicio{.ts,.spec.ts}`, `emergencia.tipos.ts`.
 - Compartidos en serie: `portal.rutas.ts`, `marco-del-portal.ts`, `portal.mensajes.ts`, `portal.config.spec.ts`, `LEEME.md`.

### 5. Dudas que solo puede resolver Ortega
- **N1.** ¿Se publica «abrir» antes de que existan la conciliación y la reapertura de la venta? Hoy la sucursal no podría volver a vender.
- **N2.** Pedir cierre con la sucursal todavía desconectada: ¿se permite? ¿Y qué ve el cajero de la sucursal mientras sigue suspendida (T-03)?
- **N3.** ¿Se puede anular una emergencia abierta por error, sin ventas, de forma distinta a «cerrar y conciliar»?
- **N4.** ¿Pueden ver la pantalla Dirección o Administración sin `activar`?
- **N5.** Quien da de alta la credencial conoce la contraseña (D4): ¿lo acepta, o se usa una invitación o un cambio obligatorio?
- **N6.** ¿Se acepta el permiso «activar o estado.consultar» para consultar, cambiando SPEC-SYN-005 §5?
- **N7.** ¿Se sigue aceptando el riesgo del `dispositivoId` no secreto (pendientes, l.61)?
- Datos pendientes: DV2-04 (minutos sin latido), el prefijo de la serie de emergencia y DV2-08 (plazo para pedir factura).
- ¿Se avisa a otros administradores cuando se abre una emergencia (relacionado con N4 de SYN-003)?

**Lo que no verifiqué:**
- El cuerpo completo de `IdentidadDeEmergencia` y `LeerSesionDeEmergencia` (me guié por sus comentarios).
- Si el central rechaza eventos de la sucursal mientras la emergencia está abierta.
- Los números CP-SYN-120 a 129 y US-SYN-024 como libres en el backlog.
- `Prototipo/GUIA-ANGULAR.md` y el interceptor del portal por dentro.
- `permisos.md` y `dudas-negocio.md`.
- Que ninguna otra rama abierta reserve estos archivos (solo leí IT-680, 681 y 682).

### Archivos clave
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/docs/08-specifications/administracion/SPEC-SYN-005-modo-emergencia.md
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/EmergenciaEnElCentral.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Api/RutasDelPortalDeSincronizacion.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Core/Core.Aplicacion/Emergencia/CredencialYSesionDeEmergencia.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/frontend/bibliotecas/portal/pantallas/pcs-y-ordenes.ts (modelo de la pantalla)
