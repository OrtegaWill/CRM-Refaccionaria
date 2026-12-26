# SPEC-CORE-001 — Organización, usuarios, acceso y permisos

| | |
|---|---|
| Módulo | CORE |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-11-30 por el dueño del producto (DEC-060) |
| Depende de | Ninguna. Es la primera especificación a construir |
| Decisiones | ADR-001, ADR-004, ADR-010; DEC-040, DEC-052, DEC-053 |

## 1. Objetivo

Que cada persona entre solo a lo que le corresponde, en su sucursal, y que el resto de los módulos tenga un contexto confiable de quién opera y dónde.

## 2. Alcance

Incluye: Organización, empresas y sucursales con su ciclo de vida; usuarios; inicio y cierre de sesión; bloqueo por intentos; consulta del historial de accesos de un usuario; bloqueo de pantalla manual (sin bloqueo por inactividad, DEC-092); roles semilla y configurables; permisos por operación con alcance y límites; aislamiento por empresa y sucursal; canal de peticiones; asistente de primera configuración, que se entrega como el comando `primera-configuracion` del servidor (DEC-117).

No incluye: Terminales (SPEC-SYN-001); autorizaciones, bitácora y parámetros (SPEC-CORE-002); licenciamiento y consola central (V1).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CORE-001 a 008, 018 |
| Reglas | BR-CORE-001, 002, 010, 013 |
| Historias | US-CORE-001 a 004 |
| Casos de uso | UC-CORE-01, 02, 03 |
| Criterios de aceptación | AC-CORE-01, 02, 09; CP-CORE-50 a 53, 61 a 66 |

## 4. Entidades y modelo de datos

`core_organizacion`, `core_empresa`, `core_sucursal`, `core_usuario`, `core_rol`, `core_permiso`, `core_rol_permiso`, `core_asignacion_rol`, `core_sesion`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Sesión | `POST /core/sesiones`, `POST /core/sesiones/renovar`, `DELETE /core/sesiones` | — |
| Organización, empresas, sucursales | `GET`, `POST`, `PUT`; `POST /{id}/suspender`, `/reactivar` | `core.sucursal.administrar` |
| Usuarios | `GET`, `POST`, `PUT /core/usuarios`; `POST /{id}/bloquear`, `/asignaciones` | `core.usuario.administrar` |
| Roles y permisos | `GET`, `POST`, `PUT /core/roles`; `GET /core/permisos` | `core.rol.administrar` |
| Mis permisos | `GET /core/sesiones/permisos` | Sesión |
| Historial de accesos de un usuario | `GET /core/usuarios/{id}/accesos?pagina&tamano` | `core.usuario.administrar` |

### 5.1 Historial de accesos (FR-CORE-006; DEC-226, SC-027)

- **Quién lo ve:** quien tiene `core.usuario.administrar` con alcance de toda la empresa, igual que el resto de `/core/usuarios` (DEC-099). No hay permiso nuevo.
- **De quién:** de un usuario visible para la empresa de la sesión (DEC-091). Otro usuario, de otra empresa u organización, responde 404 `core.no_existe`, igual que uno inexistente.
- **Qué filas:** solo las de sucursales de la empresa de la sesión (BR-CORE-001). Los accesos del mismo usuario en sucursales de otra empresa no se devuelven ni se cuentan. **Provisional (duda A2):** las filas sin sucursal no se devuelven.
- **Respuesta:** `{ datos, pagina, tamano, total }`, tamaño máximo 200, del más reciente al más antiguo.
- **Elemento:** `{ id, usuarioId, sucursalId, estado: "activa"|"cerrada"|"rechazada", motivo, fecha, cerradaEn, dispositivoId }`. `fecha` es la del inicio o del intento. Una sesión vencida que nadie cerró se sigue informando como `activa`: el estado es el guardado, no indica que alguien esté conectado. Las renovaciones no agregan filas.
- **Nunca se devuelve** contraseña, token, resumen de token ni dato de la prueba de posesión. La respuesta lleva `Cache-Control: no-store`.
- **Solo lectura:** no crea, cambia ni borra filas; no cierra sesiones (H-30 B).
- **Errores:** 400 `core.peticion_mal_formada` (paginación); 401; 403 `core.permiso.denegado`; 404 `core.no_existe`.
- **Conservación (duda A3, provisional por DEC-226):** no se purga ningún acceso hasta decidir el plazo.

## 6. Flujos

1. Inicio de sesión: la terminal envía usuario, contraseña y token de dispositivo; el servidor valida dispositivo, credenciales, estado del usuario y que tenga alguna asignación que cubra la sucursal de la terminal; emite token de acceso y de renovación.
2. Cada petición recorre el canal de `04-architecture/arquitectura-core.md` §3.
3. Evaluación de permiso: unión de los permisos de las asignaciones del usuario cuyo alcance cubre la sucursal de la sesión; para un límite, rige el mayor.
4. Suspender una sucursal: se impide si hay turnos abiertos u órdenes en proceso; después no se aceptan operaciones nuevas.

## 7. Validaciones

- Nombre de acceso único en la organización.
- Contraseña conforme a la política configurada.
- No se puede quitar el último administrador de la empresa.
- Un rol semilla se copia para modificarse; el original no se edita.
- Acceso a un recurso de otra empresa o sucursal: 404.

## 8. Excepciones y recuperación

- Cinco intentos fallidos: bloqueo temporal (parámetro) y registro.
- Token de acceso vencido: la terminal renueva sin intervención del usuario; token de renovación vencido o revocado: nuevo inicio de sesión.
- Cambio de rol: efecto inmediato, porque los permisos se consultan en cada petición.
- Usuario bloqueado con sesión activa: la siguiente petición se rechaza.

## 9. Seguridad

Contraseñas con derivación resistente y sal. Tokens de renovación guardados solo como resumen. Los permisos no viajan en el token. Toda ruta declara su permiso; una ruta sin permiso declarado hace fallar el arranque. El motivo real de un rechazo solo se muestra en el historial de accesos, a quien puede administrar usuarios; la respuesta al inicio de sesión sigue sin revelarlo.

## 10. Pruebas

Unitarias: evaluación de permisos con varias asignaciones y límites. Integración: aislamiento por cada recurso (plantilla reutilizable para todos los módulos); bloqueo por intentos; suspensión de sucursal. Seguridad: `09-testing/pruebas-seguridad.md` PS-01 a PS-08. Arquitectura: el núcleo no menciona el giro.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Organizacion`, `Empresa`, `Sucursal`, `Usuario`, `Rol`, `Permiso`, `AsignacionRol`, `Sesion` |
| Contratos | `Core.Contratos.IContextoOperacion`, `IPermisos` |
| Casos de uso | `IniciarSesion`, `RenovarSesion`, `CerrarSesion`, `CrearEmpresa`, `CrearSucursal`, `SuspenderSucursal`, `CrearUsuario`, `BloquearUsuario`, `AsignarRol`, `DefinirRol`, `ConfigurarPrimeraVez`, `ConsultarHistorialDeAccesos` |
| Infraestructura | Canal de peticiones; filtro de aislamiento en la capa de datos; registro de permisos declarados por los módulos |
| Rutas (DEC-067) | grupo `Sesiones`, grupo `Empresas`, grupo `Sucursales`, grupo `Usuarios`, grupo `Roles` |
| Migraciones | Las nueve tablas; permisos y roles semilla |
| Interfaz | Cascarón de la aplicación: inicio de sesión, menú por módulos habilitados y permisos, bloqueo de pantalla; administración de usuarios, roles y sucursales; asistente inicial. En el detalle del usuario, sección «Historial de accesos»: fecha y hora, resultado, motivo en español, sucursal y terminal, con paginación y operable con teclado |
| Orden | 1) estructura de la solución y pruebas de arquitectura; 2) organización, empresa, sucursal; 3) usuarios y sesión; 4) permisos y canal; 5) aislamiento; 6) roles semilla; 7) cascarón; 8) asistente inicial |

## 12. Preguntas abiertas

Ninguna cambia el diseño: son valores de parámetros o evaluaciones para una etapa posterior. No impidieron la aprobación (DEC-060). Los valores deben estar definidos antes de liberar; mientras tanto se construye con valores de prueba (`10-sdd/metodologia-sdd.md` §5, regla 4).

1. ~~Política de contraseña~~ **Resuelta en DEC-085:** contraseñas de 4 a 8 caracteres, contraseña temporal de 48 horas, bloqueo de 5 intentos y 15 minutos (3 bloqueos en un día obligan a desbloqueo del administrador), acceso de 10 horas sin renovación más allá. Se incorpora por SC-008. Los minutos de inactividad ya no aplican: no hay bloqueo por inactividad (DEC-092, SC-009).
   **Sesión vencida (DEC-088 a), incorporada con la misma vía que DEC-085:** cuando la sesión vence (por la vida del acceso o porque se rechaza la renovación), el cliente no destruye lo capturado. Pasa a un estado de reautenticación que pide la contraseña del mismo usuario; solo el cierre de sesión explícito, con confirmación cuando hay captura, descarta lo capturado. Los intentos fallidos al desbloquear cuentan para el bloqueo de cuenta (DEC-088 b).
2. ¿Se requiere un segundo factor para administradores? No está en las fuentes; se propone evaluarlo para la consola central.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-11-30 | Aprobada (DEC-060) |

## 14. Enmiendas

**Enmienda DEC-292 (2026-12-16, Ortega; redactada en IT-839, 2026-12-24): conservación del historial de accesos.** Sustituye la duda A3 y el último punto de §5.1 («no se purga ningún acceso hasta decidir el plazo»). DEC-283 O3 dejaba el plazo a Ortega; DEC-292 lo fijó en 12 meses.

- **Qué se purga:** las filas de `core_sesion` que forman el historial de accesos de §5.1 (estados `activa`, `cerrada` y `rechazada`) cuya `fecha` tenga más de 12 meses. `fecha` es la del inicio de sesión o del intento rechazado, no la del cierre.
- **Desde cuándo:** pasado el plazo, la fila puede purgarse. La primera ejecución de la tarea purga todo lo que ya pase de 12 meses; hasta que exista la tarea no se purga nada (hoy no existe).
- **Quién lo ejecuta:** una tarea programada del servidor de la sucursal, del mismo tipo que la purga de claves de idempotencia de CORE (`PurgaPeriodicaDeIdempotencia`), que registra cada ejecución. Frecuencia y hora: **pendiente de Ortega** (propuesta del coordinador: una vez al día, fuera del horario de mostrador).
- **Qué NO se purga:** la bitácora de hechos auditables `core_bitacora` (BR-CORE-003, solo inserción): esta tarea no la toca ni la lee. Tampoco se purga ninguna otra tabla.
- **Sesiones `activa` que nadie cerró** y que ya pasan de 12 meses: se purgan igual que las demás por su `fecha`. **Pendiente de Ortega** confirmar este criterio.
- **Efecto en la API:** ninguno en el contrato ni en los permisos. `GET /core/usuarios/{id}/accesos` devuelve lo que exista; `total` baja cuando se purga.
- **Discrepancia por corregir fuera de esta enmienda:** `modelo-fisico.md` (fila de `core_sesion`, retención) dice «purga de sesiones cerradas a los 90 días; el historial de accesos queda en bitácora». No coincide con esta enmienda: sobre `core_sesion`, rige DEC-292 (12 meses). Corregida en IT-839 (`modelo-fisico.md`, fila de `core_sesion`).
- **Construcción:** requiere su propia ficha (la tarea, su parámetro de plazo y su prueba); esta enmienda no pide código.
- **Coherencia:** no contradice A3 ni DEC-283 O3, que condicionaban la purga a que Ortega fijara el plazo; DEC-292 lo fijó.