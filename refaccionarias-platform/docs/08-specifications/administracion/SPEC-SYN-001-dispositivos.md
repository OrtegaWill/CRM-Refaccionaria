# SPEC-SYN-001 — Terminales autorizadas y bandeja de salida

| | |
|---|---|
| Módulo | SYN |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-11-30 por el dueño del producto (DEC-060) |
| Depende de | SPEC-CORE-001 |
| Decisiones | ADR-009, ADR-010, ADR-016, ADR-018; DEC-038, DEC-094 a DEC-096, DEC-314, DEC-315 |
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

**Enmienda DEC-314 (2026-12-23, Ortega; ADR-018): autorización por equipo físico.** Cada equipo se autoriza una vez con un código y queda autorizado hasta que un administrador lo suspenda o lo revoque. La identidad es un certificado guardado en el sistema operativo del equipo; el servidor guarda solo su huella SHA-256. Los equipos activados con la llave en el navegador (ADR-016) siguen entrando igual que hoy hasta la fase 3. En esta enmienda, «método anterior» es el de §5 a §9 aprobado el 2026-11-30 y «método nuevo» es el de abajo.

### §5. Contratos de API (agrega y cambia)

| Operación | Ruta | Permiso | Reemplaza |
|---|---|---|---|
| Activación de PC | `POST /syn/activacion/equipo` `{ codigo, descripcion: { nombre?, sistema }, proteccion: "tpm"\|"software" }` → 201 `{ dispositivoId, sucursal: { id, codigo, nombre }, tipo }`. **La huella se toma del certificado de la conexión TLS**, nunca del cuerpo ni de un encabezado. Sin certificado en la conexión, o con un código inválido, vencido, usado, anulado o con demasiados intentos: el mismo 422 `syn.activacion.no_valida`. Huella ya registrada en otro equipo no revocado: el mismo 422 | Sin sesión | Nueva. `POST /syn/activacion` (JWK) sigue para el método anterior hasta la fase 3 |
| Activación de móvil **[fase 2]** | `POST /syn/activacion/movil` `{ codigo, plataforma: "ios"\|"android" }` → 201 `{ dispositivoId, contrasena, descarga }`. El servidor crea una llave RSA 2048 y su certificado, guarda la huella y entrega una contraseña de un solo uso de al menos 12 caracteres al azar | Sin sesión | Nueva |
| Descarga del móvil **[fase 2]** | `GET /syn/activacion/movil/{ficha}` → el perfil (iOS) o el `.p12` con 3DES (Android). Una sola vez y durante 5 minutos; la segunda vez, o después de 5 minutos, 404 `core.no_existe` | Sin sesión | Nueva |
| Estado del equipo | `GET /syn/equipo` → 200 `{ autorizado: true, dispositivoId, nombre, tipo, sucursal: { id, codigo, nombre } }`, o 200 `{ autorizado: false, motivo }` con `motivo` = `sin-certificado`, `no-reconocida`, `suspendida` o `revocada`. Solo mira la huella de la conexión | Sin sesión | Nueva |
| Editar | `PATCH /syn/dispositivos/{id}` `{ nombre?, tipo?, version }` → 200 con la PC. Pendiente, activa o suspendida. No toca la autorización | `syn.dispositivo.administrar` | Nueva. Amplía «Renombrar» de la enmienda del 2026-12-15. **Enmienda DEC-337:** el tipo de una PC ya autorizada no se puede cambiar: 422 `syn.dispositivo.tipo_fijo`, «El tipo de una PC ya autorizada no se puede cambiar.» |
| Anular código | `DELETE /syn/dispositivos/{id}/codigo` → 204. Anula el código vigente; sin código vigente, 204 igual | `syn.dispositivo.administrar` | Nueva |
| Generar código | `POST /syn/dispositivos/{id}/codigo` admite PCs `pendiente`, `activa` y `revocada`. A una `suspendida`, 409 `syn.dispositivo.transicion_invalida` | `syn.dispositivo.administrar` | Cambia. Antes solo `pendiente` |
| Revocar | `POST /syn/dispositivos/{id}/revocar` además **cierra las sesiones abiertas del equipo** en la misma transacción. También lo hace la orden `revocarPc` del central | `syn.dispositivo.administrar` | Cambia. Ya no dice «(definitiva)» |
| Sesión | `POST /core/sesiones` y `/renovar`: con un certificado reconocido en la conexión y un equipo activo, **sin** `dispositivo: { id, desafio, firma }`. Si llega `dispositivo` con un equipo de huella, se ignora | Sin sesión | Cambia. El desafío queda solo para el método anterior |
| Identificación en cada petición | La huella del certificado de la conexión. `X-Dispositivo` vale **solo** para equipos sin huella (método anterior). Un equipo con huella identificado solo por `X-Dispositivo`, o por la prueba de posesión del método anterior: 403 `core.sesion.dispositivo_no_autorizado` | — | Cambia |

Precisiones:

- **Una PC en listas y consultas** agrega `proteccion` (`tpm`, `software`, `archivo` o `null`), `metodo` (`equipo` si tiene huella, `navegador` si no) y `codigoVenceEn` (fecha del código vigente o `null`). Nunca viajan la huella completa, el código ni la contraseña del móvil.
- **El 403** conserva `motivo`. Con un certificado que no está registrado en esta sucursal (también el de un equipo de otra sucursal): `no-reconocida`.
- **Orden `altaPc` del central** (enmienda del 2026-12-15): admite también una PC existente `activa` o `revocada` («otro código» o «autorizar de nuevo»). Con una `suspendida`, `syn.dispositivo.transicion_invalida`.
- **Códigos de error nuevos:** ninguno. Se reutilizan los de §5.
- **Enmienda DEC-337/338:** se agregan `syn.dispositivo.tipo_fijo` (DEC-337) y, para la reasignación de una PC a otra sucursal (DEC-338), `syn.pc.reasignacion.sucursal_no_al_corriente` y `syn.pc.reasignacion.turno_abierto`; se reutiliza `syn.dispositivo.transicion_invalida`. Donde dice «ninguno», rige esta enmienda.

### §6. Flujos (agrega)

1. **Autorizar una PC (método nuevo).**
   1. El administrador da de alta el equipo y genera su código; para la primera PC de la sucursal, con `codigo-primera-pc`, sin cambio.
   2. En la PC, con su cuenta de Windows de siempre y sin «Ejecutar como administrador», se ejecuta `autorizar-equipo.ps1 -Direccion <url> -Codigo <8 dígitos>`.
   3. El guion comprueba que la cuenta que lo ejecuta es la dueña del escritorio; si no, se detiene antes de usar el código.
   4. Pide permiso de administrador una vez, en modo preparar, para instalar la confianza en el servidor (lo de `confiar-pc`) y escribir `AutoSelectCertificateForUrls` sin borrar entradas existentes.
   5. Comprueba que la PC ya confía en el servidor. Si se canceló el permiso, se detiene y el código sigue vigente.
   6. Crea en `Cert:\CurrentUser\My` la llave ECDSA P-256 no exportable, en el TPM o, si falla, en el proveedor de software, con `O=Plataforma-Equipos`, uso de cliente y fecha 9999-12-30.
   7. Llama a `POST /syn/activacion/equipo` con ese certificado. Si el servidor rechaza el código, borra el certificado que creó.
   8. Al autorizar de nuevo, quita la llave anterior de la cuenta.
   9. Se cierran las ventanas del navegador y aparece el inicio de sesión.
2. **Al abrir la aplicación** se llama a `GET /syn/equipo`. Autorizado: inicio de sesión sin desafío. No autorizado: el mensaje que corresponde. Sin certificado y con identidad del método anterior en IndexedDB: el flujo de siempre (§6.1 y §6.2 originales).
3. **Autorizar de nuevo.** Sirve para una PC formateada, un teléfono cambiado o un equipo del método anterior.
   1. Se genera un código sobre el mismo equipo (`pendiente`, `activa` o `revocada`).
   2. Al usarlo, el equipo queda `activa` con la huella nueva y conserva `id`, nombre, tipo, caja e historial. La huella anterior deja de entrar y queda en la bitácora.
   3. En un equipo del método anterior, la aplicación borra su llave de IndexedDB cuando `GET /syn/equipo` confirma la huella. La fila conserva `clave_publica`, pero se ignora mientras haya huella.
   4. Si la misma PC aparece varias veces, una por navegador, se autoriza de nuevo una y el administrador revoca las demás.
4. **Revocar** cierra en la misma transacción las sesiones abiertas del equipo (puerto de CORE). Lo capturado en pantalla se conserva (DEC-090).
5. **Teléfono o tableta [fase 2].**
   1. Se instala la confianza de la sucursal y se comprueba su huella. En iPhone, además, Ajustes, General, Información, Ajustes de confianza de certificados.
   2. En Safari (iOS) o Chrome (Android) se abre `/autorizar-equipo` y se escribe el código.
   3. La página muestra la contraseña y descarga el archivo una vez. Se instala, se borra el archivo y se vuelve a abrir el sistema.
6. **Reasignar de sucursal [fase 3].** El equipo debe estar suspendido, sin turno de caja abierto y con su sucursal al corriente con el central. El central lo revoca en la sucursal de origen y, cuando esta confirma, lo da de alta activo en la de destino con la misma huella. Hasta la fase 3 se da de alta en la otra sucursal con un código.

### §7. Validaciones (agrega y cambia)

- **Estados (cambia):** `revocada` deja de ser definitiva. Vuelve a `activa` solo con un código nuevo usado por el equipo. `suspendida` no admite código: primero se reactiva o se revoca.
- **Nombre al autorizar de nuevo una revocada:** si otra PC no revocada de la sucursal ya tiene ese nombre, generar el código responde 422 `syn.dispositivo.nombre_repetido` y hay que renombrar primero.
- **Licencia [P4]:** generar el código de una revocada pide lugar en la licencia, igual que `reactivar` (SPEC-SYN-004 §5.3), sin `repone`.
- **Huella única** entre los equipos no revocados de la base. Un intento con una huella ya vigente en otro equipo cuenta como intento fallido y responde el 422 uniforme.
- **Las dos activaciones** (equipo y móvil) siguen las reglas de código de siempre: 8 dígitos, un uso, 15 minutos, 5 fallos por origen y por código en 15 minutos, y el mismo 422.
- **Tipos de terminal [fase 2]:** se agregan `movil` y `tableta` con todos los módulos (`*`). Lo que la persona puede hacer lo limita su rol.
- **El certificado del equipo no vence** (9999-12-31). No hay vencimiento ni suspensión por inactividad del equipo, ni límite de horas sin internet.

**Datos y reversa (migración `syn/0028`).**

| Tabla | Cambio |
|---|---|
| `syn_dispositivo` | `huella BINARY(32) NULL` |
| `syn_dispositivo` | `proteccion VARCHAR(10) NULL` con CHECK `proteccion IS NULL OR proteccion IN ('tpm','software','archivo')` (`syn/0028`); `syn/0030` lo amplía a `proteccion IS NULL OR proteccion IN ('tpm', 'software', 'archivo', 'enclave')` (ver la enmienda de abajo) |
| `syn_dispositivo` | `huella_vigente BINARY(32) GENERATED ALWAYS AS (CASE WHEN estado = 'revocada' THEN NULL ELSE huella END) VIRTUAL`, con índice único `uq_syn_dispositivo_huella_vigente`, el mismo patrón que `nombre_vigente` (`syn/0003`) |
| `syn_dispositivo` | `ck_syn_dispositivo_clave` pasa a: `(estado IN ('activa','suspendida') AND (clave_publica IS NOT NULL OR huella IS NOT NULL) AND activada_en IS NOT NULL) OR (estado = 'pendiente' AND clave_publica IS NULL AND huella IS NULL) OR estado = 'revocada'`, y `proteccion IS NULL` si `huella IS NULL` |
| `syn_tipo_dispositivo` | **[fase 2]** `movil` y `tableta` en su propia migración (siguiente libre) |
| `syn_codigo_activacion` | Sin cambio |

- La migración no borra ni modifica filas.

**Enmienda: valor `enclave` (migración `syn/0030`, IT-861 parte B; ADR-018; DEC-326).** La llave del equipo de una Mac vive en el Secure Enclave y no se puede exportar; se registra como `proteccion = 'enclave'`.

- **Cambio:** solo el CHECK `ck_syn_dispositivo_proteccion` de `syn_dispositivo`: `proteccion IS NULL OR proteccion IN ('tpm', 'software', 'archivo', 'enclave')`. No modifica ni borra filas; las existentes (`tpm`, `software`, `archivo` o `NULL`) lo siguen cumpliendo.
- **`llavero` no se admite:** una llave en el llavero de macOS no puede garantizarse no exportable (DEC-326).
- **Reversa:** el guion manual `database/reversas/syn/0030_proteccion_enclave.reversa.sql`, fuera de `database/migrations/`. Se niega si hay equipos `enclave` sin revocar; respalda los revocados en `syn_dispositivo_proteccion_respaldo`, restaura el CHECK anterior y se puede repetir.
- **Reversa:** el guion manual `database/reversas/syn/0028_huella_del_equipo.reversa.sql`, fuera de `database/migrations/` para que el arranque no lo corra.
  1. Se niega (`SIGNAL`) si existe una fila `activa` o `suspendida` con `huella` y sin `clave_publica`. Esas PCs se revocan antes desde Administración, y revocar no borra datos.
  2. Copia `id`, `huella` y `proteccion` de las filas con huella a `syn_dispositivo_huella_respaldo`, que se conserva.
  3. Restaura el CHECK original y quita el índice, `huella_vigente`, `proteccion` y `huella`.
  4. Quita la fila de `0028` de `syn_migracion`, la tabla de control del ejecutor.
  - Sin ese paso, la versión anterior no arranca, porque el ejecutor se detiene si falta un guion ya aplicado (`Compartido/Migraciones/EjecutorMigraciones.cs:55`).
  - La reversa va siempre junto con volver a la versión anterior. Con la versión nueva instalada, el arranque aplicaría `0028` otra vez.
  - La otra vuelta atrás, la de siempre, sigue valiendo: restaurar el respaldo tomado antes de actualizar (`database/LEEME.md:19`).
- **Huella en la réplica (fase 1):** la huella viaja al central en `syn.pc.actualizada` como campo opcional de la v1 desde la fase 1 (IT-857; adición de la segunda revisión Opus de IT-841, punto 1), para que la réplica del central cumpla el mismo CHECK. Eso enmienda también SPEC-SYN-002 y SPEC-SYN-005 §7 fila 2.

### §8. Excepciones y recuperación (agrega)

| Qué pasa | PC con Windows | iPhone y iPad **[fase 2]** | Android **[fase 2]** |
|---|---|---|---|
| Borrar datos del navegador, cerrar, reiniciar | Sigue | Sigue (por probar en fase 0) | Sigue, con un toque para elegir el certificado tras reiniciar |
| Otra cuenta de Windows | No entra: «vuelve a la de siempre» | — | — |
| Formatear, restablecer, quitar el certificado o el perfil, cambiar de equipo, cambiar la tarjeta madre o borrar el TPM | Código nuevo («autorizar de nuevo») | Código nuevo | Código nuevo |
| Cambia la IP o la dirección del servidor | Sigue, si el certificado del servidor cubre la dirección nueva | Igual | Igual |
| Se renueva el certificado del servidor | Sigue | Sigue (por probar en fase 0) | Sigue (por probar en fase 0) |
| Sucursal sin internet | Sigue: se valida contra el servidor de la sucursal | Igual | Igual |
| Sucursal caída, emergencia contra el central | No abre sesión de emergencia hasta la fase 3 | Igual | Igual |

- Los equipos del método anterior conservan §8 original («claves borradas del navegador: nueva activación»). Para ellos, «nueva activación» es «autorizar de nuevo» con el método nuevo.
- **Certificado del servidor:** si el archivo renovado está dañado o no se puede abrir, el servidor sigue con el anterior y lo registra. El aviso amarillo a 30 días (DEC-214) solo aparece si la renovación lleva un mes fallando.

### §9. Seguridad (reemplaza el párrafo para el método nuevo)

- El servidor guarda solo la huella SHA-256 del certificado de cada equipo, nunca el certificado ni la llave.
- La huella se toma **siempre** del certificado de la conexión TLS (`HttpContext.Connection.ClientCertificate`). Una huella en un encabezado o en el cuerpo se ignora. Única excepción **[fase 3]:** el central detrás de Caddy recibe la huella en un encabezado que Caddy sobrescribe siempre, y solo la acepta de su proxy de confianza.
- Kestrel pide el certificado sin exigirlo (`AllowCertificate`) y acepta autofirmados. Quién entra lo decide la huella registrada.
- La huella llega a SYN por un puerto de `Core.Contratos` distinto de `IVerificadorDispositivo`, que no recibe texto del cliente. `X-Dispositivo` nunca basta para abrir sesión (`BastaParaAbrirSesion = false`).
- **[fase 2]** El certificado y la llave de un móvil viven solo en memoria hasta su descarga: nunca en disco, base ni registro. Se usan RSA 2048, `.p12` con 3DES y una contraseña de al menos 12 caracteres al azar.
- Las pruebas generan sus certificados en memoria. En el repositorio no hay llaves, certificados ni datos reales.
- Las rutas sin sesión agregan `POST /syn/activacion/equipo`, `GET /syn/equipo` y, **[fase 2]**, `POST /syn/activacion/movil` y `GET /syn/activacion/movil/{ficha}`.
- La activación, el «autorizar de nuevo» con la huella anterior y la revocación con sus sesiones cerradas quedan en la bitácora.
- Hasta la fase 3, la llave no extraíble en IndexedDB sigue siendo la excepción declarada, solo para los equipos del método anterior.

### Criterios de aceptación de esta enmienda

Cada uno se verifica con una prueba que pasa o falla (filtros en `04-plan-de-iteraciones.md`).

| Caso (documento, «Pruebas que deben pasar») | Resultado esperado | Fase |
|---|---|---|
| CA-314-01 Mismo código usado dos veces a la vez | Un solo equipo autorizado | 1 |
| CA-314-02 Código vencido, usado, anulado o equivocado | El mismo 422 `syn.activacion.no_valida` | 1 |
| CA-314-03 Conexión sin certificado o con uno no registrado | 403 con su `motivo` | 1 |
| CA-314-04 Huella enviada en un encabezado o en el cuerpo | Se ignora: no autoriza ni identifica | 1 |
| CA-314-05 Equipo con huella que solo manda `X-Dispositivo` | 403 | 1 |
| CA-314-06 Suspender o revocar con sesión abierta | 403 en la petición siguiente; al revocar, la sesión queda cerrada en `core_sesion` | 1 |
| CA-314-07 Guion abierto con otra cuenta de Windows | Se detiene antes de usar el código | 1 |
| CA-314-08 Autorizar de nuevo un equipo revocado | Mismo id, caja e historial; la huella anterior ya no entra | 1 |
| CA-314-09 Descargar dos veces el certificado de un móvil | La segunda falla | 2 |
| CA-314-10 Certificado de un equipo de otra sucursal | 403 `no-reconocida` | 1 |
| CA-314-11 Equipo con el método anterior | Sigue entrando (desafío, firma y `X-Dispositivo`) | 1 |
| CA-314-12 Certificado del servidor con menos de 60 días | Se renueva solo, sin reiniciar, y los equipos siguen entrando | 1 |
| CA-314-13 Archivo del certificado nuevo dañado | Sigue el anterior y queda registrado | 1 |

**Mutaciones que deben hacer fallar una prueba (DEC-110):**

| Mutación | La mata |
|---|---|
| M-314-1 No comparar la huella (aceptar cualquier certificado presentado) | CA-314-03 y CA-314-10 |
| M-314-2 No mirar el estado en cada petición (usar el de la sesión o uno en caché) | CA-314-06 |
| M-314-3 Aceptar la huella desde un encabezado o el cuerpo | CA-314-04 |
| M-314-4 No invalidar la huella anterior al autorizar de nuevo | CA-314-08 |
