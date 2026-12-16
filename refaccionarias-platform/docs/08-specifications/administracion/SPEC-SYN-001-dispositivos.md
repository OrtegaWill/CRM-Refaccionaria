# SPEC-SYN-001 — Terminales autorizadas y bandeja de salida

| | |
|---|---|
| Módulo | SYN |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-11-30 por el dueño del producto (DEC-060) |
| Depende de | SPEC-CORE-001 |
| Decisiones | ADR-009, ADR-010, ADR-016; DEC-038, DEC-094 a DEC-096 |
| Cambios | SC-010 (terminal por par de claves), incorporado el 2026-11-30 |

## 1. Objetivo

Que solo los equipos autorizados operen y que cada operación deje listo su evento para una consolidación futura.

## 2. Alcance

Incluye: Registro de terminales y tipos; activación local por código con par de claves generado en la PC (ADR-016); prueba de posesión con desafío firmado al iniciar y al renovar la sesión; validación del estado de la PC en cada petición; suspensión, reactivación y revocación; comando del servidor para activar la primera PC; registro del dispositivo en cada operación; indicador de conexión; escritura de la bandeja de salida.

No incluye: Envío, recepción, cola de revisión, distribución, monitoreo y consola central (V1); operación sin servidor de sucursal (V2); modo emergencia contra el central (V2; SPEC-SYN-005, ADR-015).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-SYN-001 a 006 |
| Reglas | BR-SYN-001 a 004 |
| Historias | US-SYN-001 a 004 |
| Casos de uso | UC-SYN-01 |
| Criterios de aceptación | AC-SYN-01, 02, 03; CP-SYN-50 a 52 |

## 4. Entidades y modelo de datos

`syn_dispositivo`, `syn_codigo_enrolamiento`, `syn_bandeja_salida`. Diccionario de datos §13. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Terminales | `GET /syn/dispositivos` (paginado; `estado`, `tipo`); `POST /syn/dispositivos` `{ nombre, tipo }` → 201 con la PC en estado `pendiente` (también nace así por orden del central; ver «Enmienda del 2026-12-15»); `GET /syn/dispositivos/{id}`; `POST /{id}/codigo` → 201 `{ codigo, venceEn }`; `POST /{id}/suspender`, `/reactivar`, `/revocar` (definitiva) | `syn.dispositivo.administrar` |
| Activación | `POST /syn/activacion` `{ codigo, clavePublica (JWK EC P-256: kty, crv, x, y), descripcion: { nombre?, navegador, sistema } }` → 201 `{ dispositivoId, sucursal: { id, codigo, nombre }, tipo }`. Código inválido, vencido, usado o con demasiados intentos: el mismo 422 `syn.activacion.no_valida` | Sin sesión |
| Desafío | `POST /syn/desafios` `{ dispositivoId }` → 200 `{ desafio, venceEn }`. El desafío son 32 bytes aleatorios en base64url, de un solo uso, con vida de 60 segundos. PC desconocida, suspendida o revocada: 403 `core.sesion.dispositivo_no_autorizado` | Sin sesión |
| Sesión con prueba de posesión | `POST /core/sesiones` y `POST /core/sesiones/renovar` agregan al cuerpo `dispositivo: { id, desafio, firma }`. La firma es ECDSA P-256 con SHA-256 sobre los bytes UTF-8 del texto `desafio`, en formato IEEE P1363 (r‖s, el de WebCrypto) y codificada en base64url. Firma inválida, desafío vencido o usado: 403 `core.sesion.dispositivo_no_autorizado` | Sin sesión |
| Identificación en cada petición | Encabezado `X-Dispositivo: <dispositivoId>`. El identificador no es secreto. El canal comprueba que la PC de la sesión sea esa y que siga activa | — |
| Estado | `GET /syn/estado` → `{ internet, central }`; `central` vale `no-configurado` mientras no exista el central | Sesión |

Precisiones del contrato (coordinador, 2026-11-30, DEC-076 A; contrato primero para IT-017 y el servidor de SYN-001a):

- **Una PC en listas y consultas:** `{ id, nombre, tipo, estado, sucursalId, descripcion: { navegador, sistema }, activadaEn, ultimaActividadEn, version }`.
  - `estado` vale `pendiente`, `activa`, `suspendida` o `revocada`.
  - Las fechas siguen ISO 8601 y valen null si no aplican.
  - La lista es paginada `{ datos, pagina, tamano, total }`, como en CORE.
- **El 403 de una PC no autorizada** (`core.sesion.dispositivo_no_autorizado`), cuando la petición identifica a una PC registrada, agrega el campo `motivo`: `suspendida`, `revocada` o `no-reconocida`. Así la aplicación puede ofrecer «Activar de nuevo» solo si la PC está revocada o no se reconoce.
- **Códigos de error:**
  - 422 `syn.dispositivo.es_el_de_la_sesion`: suspender o revocar la PC propia;
  - 422 `syn.dispositivo.nombre_repetido`;
  - 422 `syn.dispositivo.tipo_no_valido`;
  - 409 `syn.dispositivo.transicion_invalida`;
  - 409 `core.version_obsoleta`;
  - 404 `core.no_existe`, también para la PC de otra sucursal;
  - 422 `syn.activacion.no_valida`, uniforme.

## 6. Flujos

1. **Activación (ADR-016).**
   1. Un administrador registra la PC y genera su código.
   2. En la PC, la aplicación genera con WebCrypto un par ECDSA P-256 con la clave privada **no extraíble**, y la guarda en IndexedDB junto con el `dispositivoId`.
   3. La PC envía el código y la clave pública.
   4. El servidor valida el código y guarda la clave pública. La PC queda `activa`.
   5. **Primera PC:** el comando del servidor `codigo-primera-pc --nombre <n> --tipo <t>` registra la PC y escribe su código en la consola. Queda en el historial y funciona en Windows y en Linux sin red. Si ya hay una PC activa, sirve también para recuperarse, con confirmación en la consola.
2. **Prueba de posesión.** Antes de iniciar o renovar la sesión, la aplicación pide un desafío, lo firma y lo envía con las credenciales. El servidor verifica la firma con la clave pública y ata la sesión a la PC.
3. **Validación en cada petición.** El canal comprueba que la PC de la sesión siga activa. Una PC suspendida o revocada recibe 403 en la petición siguiente, y la aplicación conserva lo capturado (DEC-090). La última actividad se registra a lo más cada 5 minutos por PC (DEC-094).
4. Tipo de terminal: una tabla de configuración indica qué módulos admite cada tipo.
5. Bandeja de salida: el servicio de eventos del núcleo inserta el evento en la misma transacción, con secuencia consecutiva por sucursal.

## 7. Validaciones

- Código de 8 dígitos, un solo uso, 15 minutos. Si nació por una orden del central (`altaPc`), vence a los 15 minutos de generarse en el central, no de llegar a la sucursal.
- Activación: 5 intentos fallidos por origen en 15 minutos; después, 15 minutos de espera. La respuesta es la misma 422 en todos los casos (DEC-094).
- Activación, además, por código: 5 intentos fallidos con el mismo código, desde cualquier origen, en 15 minutos, ponen en espera ese código 15 minutos, con la misma respuesta (DEC-112, punto 5; DEC-212, N-07). Los intentos de más de 30 minutos (la ventana más la espera: lo más que cuenta la regla) se borran en el siguiente intento de activar.
- Desafíos: el mismo límite por origen (DEC-212, N-06). Cuenta como intento fallido el desafío emitido que no se contesta con una firma válida; con 5 en 15 minutos no se emite otro a ese origen durante 15 minutos: 429 `syn.desafio.demasiados_intentos`. Contestarlo con una firma válida lo descuenta, aunque la contraseña falle. Una petición de una PC no autorizada sigue recibiendo su 403 y no cuenta.
- Nombre de terminal único por sucursal.
- No se puede suspender ni revocar la PC desde la que se opera (DEC-091, DEC-094).
- Tipos de terminal (DEC-095): `caja`, `mostrador`, `almacen`, `administracion` y `taller` (este último en E2).
- Estados: `pendiente` (registrada, sin activar), `activa`, `suspendida` (reversible) y `revocada` (definitiva; se activa de nuevo como otra PC).

## 8. Excepciones y recuperación

- Claves borradas del navegador (datos del sitio, otro navegador o perfil, ventana privada): nueva activación.
- PC suspendida o revocada con la sesión abierta: la siguiente petición se rechaza y la aplicación conserva lo capturado (DEC-090).
- Bandeja de salida sin central configurado: se conserva completa; la purga solo borra lo enviado (DEC-139).

## 9. Seguridad

El servidor guarda solo la clave pública de cada PC, nunca un secreto. La clave privada es no extraíble y vive en IndexedDB: es la única excepción declarada a la regla de no guardar credenciales en el navegador. Requiere HTTPS en la red local (ADR-016, punto 10); en desarrollo, `localhost` cuenta como contexto seguro. Las rutas sin sesión son salud, activación, desafío, inicio y renovación. La activación queda en el historial y, con SPEC-CORE-002, en bitácora.

## 10. Pruebas

Integración: petición sin dispositivo; dispositivo de otra sucursal; código vencido y reutilizado; enrolamiento sin internet; tipo de terminal no admitido; evento presente si y solo si la operación se confirmó; secuencia sin huecos en concurrencia. Seguridad: PS-03, PS-04.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Dispositivo`, `CodigoEnrolamiento`, `EventoSalida` |
| Contratos | `Sincronizacion.Contratos.IDispositivos`; implementa el almacén de eventos que usa `Core.Contratos.IEventos` |
| Casos de uso | `RegistrarDispositivo`, `RenombrarDispositivo`, `CrearPcPorOrden`, `GenerarCodigo`, `ActivarDispositivo`, `EmitirDesafio`, `VerificarPosesion`, `SuspenderDispositivo`, `ReactivarDispositivo`, `RevocarDispositivo`, `ConsultarEstadoConexion`, `PurgarEventos` |
| Infraestructura | Paso de dispositivo en el canal de peticiones |
| Rutas (DEC-067) | grupo `Dispositivos`, grupo `Enrolamiento`, grupo `Estado` |
| Migraciones | Tres tablas; tipos de terminal y módulos admitidos |
| Interfaz | Administración de terminales; pantalla de enrolamiento; indicadores de conexión en la barra superior |
| Orden | 1) dispositivos; 2) enrolamiento; 3) validación en el canal; 4) tipos de terminal; 5) bandeja de salida; 6) indicadores |

## 12. Preguntas abiertas

Ninguna cambia el diseño: son valores de parámetros o evaluaciones para una etapa posterior. No impidieron la aprobación (DEC-060). Los valores deben estar definidos antes de liberar; mientras tanto se construye con valores de prueba (`10-sdd/metodologia-sdd.md` §5, regla 4).

1. ~~Tipos de terminal del cliente y qué módulos abre cada uno~~ **Resuelta (DEC-095):** Caja, Mostrador, Almacén, Administración y Taller (E2).
2. ~~Retención de eventos mientras no exista el central~~ **Resuelta (DEC-139, sustituye a DEC-096):** lo no enviado nunca se purga.

**Cambio incorporado (SC-010, ADR-016) el 2026-11-30:** la credencial de la terminal es un par de claves con prueba de posesión (§2, §5 a §9 y §11).

**Nota (SC-036; DEC-243, ADR-015, SC-009 §3):** el comportamiento de E1 de esta especificación no cambia. Los dos requisitos que SC-009 §3 anunció quedan así: (a) que el central conozca las PCs enroladas y sus revocaciones lo da la réplica de la clave pública y del estado de la PC (ADR-016, SPEC-SYN-002); (b) en emergencia no se reconoce el token de la sucursal: el central emite uno propio de 10 horas, atado a la PC, contra la credencial de emergencia del usuario (ADR-015 punto 6; SPEC-SYN-005). Nada de esto se programa en SYN-01 a E1.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-11-30 | Aprobada (DEC-060) |

**Precisiones después de IT-018 (DEC-112):** `internet` en `/syn/estado` vale `conectado`, `sin-conexion` o `desconocido`; el nombre es único solo entre las PCs no revocadas; revocar una PC pendiente cancela el registro e invalida su código; los intentos de activación se cuentan por IP y por código; la restricción tipo de terminal → módulo se aplica en el canal con la primera ruta de VEN, CAT o INV, y CORE y SYN se admiten siempre (SC-011).

**Enmienda del 2026-12-15 (DEC-280, DEC-281, DEC-283; administración de PCs desde el portal):**
- **Alta por orden (§5 y §7).** Con enlace activo, una PC `pendiente` también nace por la orden `altaPc` del central (SPEC-SYN-002 §10), con el identificador que el central le dio. Su código de activación puede llegar ya resumido: la sucursal guarda el SHA-256 y nunca conoce el código en claro. Si la PC ya existe `pendiente`, la orden anula los códigos vigentes y guarda el nuevo ("otro código"); si existe en otro estado, rechaza con `syn.dispositivo.transicion_invalida`. El alta local y `codigo-primera-pc` siguen existiendo para una sucursal sin enlace.
- **Renombrar (§5).** Una PC `pendiente`, `activa` o `suspendida` se renombra; el nombre sigue siendo único entre las no revocadas (422 `syn.dispositivo.nombre_repetido`).
- **Eventos.** La sucursal publica `syn.pc.actualizada` también al registrar y al renombrar una PC, para que el central conozca las pendientes.
- **Casos de uso nuevos (§11):** `RenombrarDispositivo` y `CrearPcPorOrden`. Rutas del portal y sus permisos: SPEC-SYN-003 §6.
- **Historial (dato pendiente de retención):** una PC suspendida o revocada que recibe 403 en el desafío o en el canal sigue sin contar como intento (§7); para el historial del portal se agrega por PC y por hora el evento `syn.pc.rechazada` (SPEC-SYN-003 §6).

**Enmienda del 2026-12-04 (DEC-212, N-06 y N-07; IT-246):** límite de desafíos por origen, intentos de activación contados también por código y purga de los intentos viejos (§7).
