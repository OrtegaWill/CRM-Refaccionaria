Propuesta y definición — Autorización de dispositivos en la refaccionaria
Fecha: 2026-12-08
Estado: Propuesta para revisión de Ortega. No es código, no se implementó nada.
Fuentes:
Método ejemplo (móvil): Autorizacion_dispositivos_ejemplo_v1.md — Flutter + Laravel Sanctum, implementación existente en otro sistema. Describe vinculación por código, PIN de 4 dígitos y token mobile:<deviceId>.
Cómo funciona hoy la refaccionaria: docs/propuestas/autorizacion-de-dispositivos-como-funciona-hoy-2026-12-08.md en OrtegaWill/CRM-Refaccionaria, diagnóstico de solo lectura sobre origin/main c353f1b7, nivel 1, IT-018, SPEC-SYN-001, ADR-016.
Acceso al repo para este análisis: autorizado por Ortega el 2026-12-07 23:34 CST, solo lectura.
Regla de este documento: lo que dice “hoy” viene del documento de cómo funciona hoy, no de una nueva revisión de código. Si el código cambió desde c353f1b7, Claude debe verificarlo antes de implementar y corregir esta propuesta.

1. Resumen en una página
Hoy la refaccionaria ya tiene dos candados separados — persona y computadora — y ya tiene el mecanismo criptográfico fuerte: par de claves ECDSA P-256, clave privada no extraíble en IndexedDB, clave pública en syn_dispositivo, desafío de 32 bytes, firma P1363 y 403 en la siguiente petición si la PC se suspende o revoca.
Lo que no tiene hoy, y lo que el método ejemplo sí tiene, es la vinculación a una terminal concreta y el ciclo de vida administrativo completo del dispositivo: código ligado a una terminal, reasignación con guardas, lista por sucursal, historial por PC y revocación que también cierra sesiones.
Esta propuesta no copia el método ejemplo tal cual. No se puede: el ejemplo es Flutter + Laravel Sanctum, la refaccionaria es Angular/PWA + ASP.NET Core + MySQL 8.4. La propuesta traduce cada pieza del ejemplo a nuestro stack y conserva lo que hoy ya es más fuerte que el ejemplo: la prueba de posesión con clave privada.
Decisión central, para que no se pierda:
Se conserva el par de claves ECDSA P-256 como identidad del dispositivo. No se sustituye por un UUID installationId desnudo. Un UUID copiado por cualquiera bastaría para suplantar la instalación; una firma con la clave privada no. El installationId UUID v7 del ejemplo se adopta solo como identificador lógico estable de la instalación, atado a ese par de claves, nunca como única prueba.
2. Cómo funciona hoy (resumen verificado en el documento del 8-dic)
Identidad de la PC no es la máquina: es un par de claves que el navegador genera y guarda en IndexedDB, base plataforma-pc, tienda identidad, clave pc (almacen-identidad.ts). Por eso la identidad es de un navegador, un perfil y un origen.
Cambiar de navegador vuelve a pedir el código, y cambiar de dirección (https://localhost frente a https://11.254.29.90) también. Es comportamiento especificado, no un fallo del servidor. El servidor no filtra por Host ni Origin.
Cerrar y reabrir el navegador, o apagar y encender, no pide código, salvo ventana privada, “borrar datos al cerrar”, limpiar datos del sitio o desalojo por falta de disco. La app hoy no pide almacenamiento persistente.
Activar desde la segunda dirección o el segundo navegador crea otra PC registrada para la misma laptop; el administrador la verá como un equipo más.
Flujo de activación: administrador da de alta la PC en Administración → PCs (nombre, tipo, sucursal) y genera código de 8 dígitos; para la primera PC existe el comando codigo-primera-pc. En la PC se abre el sistema, si no hay identidad en IndexedDB muestra “Activar esta computadora”, se escribe el código, el navegador genera el par de claves y POST /api/v1/syn/activacion envía código y clave pública. El servidor valida vigencia, no usado, no vencido, guarda la clave pública y pasa la PC a activa.
Cada inicio de sesión: POST /syn/desafios (sin sesión), firma del desafío con la privada, POST /core/sesiones con usuario, contraseña y dispositivo: { id, desafio, firma }. El servidor verifica la firma y que la PC esté activa. Falla = 403 core.sesion.dispositivo_no_autorizado, con motivo suspendida, revocada o no-reconocida cuando la PC está registrada. Usuario o contraseña incorrectos = 401.
Cada petición con sesión: el canal comprueba que X-Dispositivo sea el de la sesión y que la PC siga activa. Suspendida o revocada = 403 en la petición siguiente. Última actividad como máximo cada 5 minutos.
Administración hoy: listar con filtros por estado y tipo, alta, generar código, suspender, reactivar, revocar, última actividad y protección contra revocar la PC propia. No existe todavía: reasignar tipo o nombre, listar por sucursal (la lista es la de la sesión) ni historial de accesos por PC (hoy solo por usuario).
Pantallas hoy: activación con mensaje genérico, no explica que navegador, perfil o dirección son distintos ni cuál es la dirección habitual. Inicio de sesión: 403 sin motivo = texto genérico; suspendida tiene mensaje propio; revocada y no-reconocida ofrecen “Activar de nuevo”. El 429 de demasiados desafíos cae en el mensaje genérico aunque el texto existe.
Seguridad que sí garantiza: PC sin activar no opera aunque esté en la red, clave privada no está en el servidor, código y desafíos no están en claro, terminal de desarrollo con token fijo solo en Development y Pruebas, no se usa MAC, IP, nombre de Windows ni cookies como identidad.
Límite de fondo: el sistema identifica una instalación de navegador, no la máquina física. Para que una PC se autorice una sola vez para todos los navegadores y direcciones, la identidad tendría que guardarse fuera del navegador. La propuesta de certificado de cliente y la fase 2 (servicio local con DPAPI/TPM) fueron presentadas y no aprobadas; Ortega redactará cómo debe funcionar. Esta propuesta no las implementa.
3. Cómo funciona el método ejemplo (resumen)
Identidad local: en el primer uso la app crea un installationId UUID v7, guardado en local_device_identities. No usa identificador de hardware ni del SO.
Código de vinculación: administrador selecciona una terminal activa y genera código XXXX-XXXX, un solo uso, 15 minutos. Se guarda solo el hash SHA-256 del código sin guiones, una pista con los últimos 4 caracteres, organización, tienda, caja y creador. La UI lo muestra, puede mostrarlo como código de barras y lista solo la pista para autorizaciones aún vigentes.
Consumo: POST /api/v1/device-links/consume con code, installation_id, name, platform (ios/android) y app_version. Límite throttle:10,1, transacción con bloqueo de fila (lockForUpdate), normaliza el código (quita no alfanuméricos, mayúsculas, SHA-256), responde 422 si no existe, ya fue usado, revocado, expiró, tienda inactiva o caja inactiva. Si la instalación ya pertenece a otra terminal, solo permite moverla si está revocado e inactivo, sin caja abierta, con cero eventos pendientes y last_outbox_empty_at. Crea o actualiza el dispositivo, lo asigna a la terminal, lo activa, quita revocación, registra versión, is_system falso, marca el código como usado. No inicia sesión ni entrega token.
Login: POST /api/v1/auth/login con username, pin de exactamente 4 dígitos, device_installation_id y app_version. Normaliza usuario a minúsculas, verifica usuario y tienda activos, bloqueo 429 si locked_until está en futuro, 5 PIN fallidos bloquean 5 minutos, busca el dispositivo, 403 si no existe, inactivo, revocado, caja inactiva o caja de otra tienda. Si pasa: reinicia intentos, actualiza last_seen_at y versión, elimina el token previo del mismo usuario para ese dispositivo y crea un token Sanctum mobile:<deviceId> con capacidades del rol y vencimiento de 12 horas. La app compara el installation_id de la respuesta con su identidad local; si difieren, cancela con error de conflicto.
Después del login: token y sesión en flutter_secure_storage, identidad local actualizada con tienda, ID remoto, caja y usuario activo, verificador local de PIN para desbloqueo sin conexión con PBKDF2-HMAC-SHA256, 120,000 iteraciones, sal de 16 bytes, comparación en tiempo constante. Sin usuario local activo con verificador, solo quedan disponibles configuración y sincronización; POS, productos, compras y caja no se habilitan.
Uso posterior: además de Sanctum, el servidor verifica que el token empiece por mobile:, extrae el ID de dispositivo, carga dispositivo y caja, y confirma activo, no revocado, caja activa y misma tienda. Si falla, 403 “El dispositivo ya no está autorizado”. Revocar impide nuevos logins y el uso de tokens existentes.
Revocación y logout: revocar pone is_active falso, registra revoked_at y elimina tokens mobile:<deviceId>. Se puede autorizar otra vez, pero no si la terminal asignada sigue inactiva. Desactivar una terminal desactiva y revoca todos sus dispositivos y elimina sus tokens. Cerrar sesión borra el token en servidor y localmente, y borra el verificador offline y el usuario local activo. Cerrar sesión no revoca el dispositivo.
Cambio de tienda: protegido en servidor y en cliente. Exige dispositivo revocado e inactivo, sin caja abierta y sin eventos pendientes, y borra transaccionalmente conflictos, colas, ventas, compras, productos, inventario, usuarios en caché y ajustes locales.
4. Comparación: qué ya existe, qué falta, qué choca
Pieza
Método ejemplo
Refaccionaria hoy
Decisión en esta propuesta
Identidad del dispositivo
UUID v7 generado por la app, sin hardware ni SO
Par de claves ECDSA P-256, privada no extraíble en IndexedDB, pública en syn_dispositivo
Conservar ECDSA. Añadir installationId UUID v7 solo como ID lógico, atado al par de claves. No sustituir la firma por un UUID.
Código de vinculación
XXXX-XXXX, 1 uso, 15 min, hash SHA-256, pista últimos 4, ligado a caja
8 dígitos, 1 uso, 15 min, solo hash SHA-256
Conservar 8 dígitos. Adoptar del ejemplo: código ligado a una terminal concreta, pista visible, lista de códigos vigentes solo con pista, y mostrarlo como código de barras si la pantalla lo permite.
Consumo del código
POST /device-links/consume, transacción, lockForUpdate, 422 por usado/revocado/expirado/tienda o caja inactiva
POST /syn/activacion con código + clave pública, valida vigencia/no usado/no vencido
Adoptar las guardas del ejemplo en /syn/activacion: transacción, bloqueo de fila, 422 con motivo por caja inactiva, y rechazo de mover una instalación a otra terminal salvo que cumpla las guardas de la §8.
Vinculación a terminal
Dispositivo asignado a una terminal (register_id) desde el código
PC registrada con sucursal y tipo, sin terminal asignada
Añadir vinculación a terminal. Es el cambio central de esta propuesta. Ver §5.
Login
Usuario + PIN 4 dígitos + device_installation_id
Usuario + contraseña 4–8 caracteres + dispositivo: { id, desafio, firma }
Conservar contraseña. No cambiar a PIN de 4 dígitos como credencial principal. El PIN del ejemplo no se adopta como login del POS; ver §7.
Bloqueo por intentos
5 PIN fallidos = bloqueo 5 min, 429 con retry_after_seconds
5 fallos seguidos = bloqueo 15 min, 3er bloqueo del día = bloqueado hasta que un administrador libere
Conservar la política actual (IT-015), más estricta. No bajarla a 5 minutos.
Token / sesión
Sanctum mobile:<deviceId>, 12 h, capacidades por rol
Sesión con acceso de 15 min, renovación hasta 10 h desde el inicio, X-Dispositivo en cada petición
Conservar sesión actual. Adoptar del ejemplo: nombrar/registrar la sesión por dispositivo y revocar sesiones al revocar el dispositivo, no solo 403 en la siguiente petición.
Verificación posterior
En cada sincronización: token mobile:, dispositivo, caja, tienda
En cada petición: X-Dispositivo = PC de la sesión y PC activa
Ya existe en espíritu. Hacerlo explícito y con el mismo mensaje de error en todas las rutas.
Revocación
is_active falso, revoked_at, borra tokens mobile:<deviceId>
suspendida / revocada, 403 en la siguiente petición
Añadir borrado de sesiones al revocar, como el ejemplo. Cerrar sesión sigue sin revocar el dispositivo.
Desactivar caja
Desactiva y revoca todos sus dispositivos, borra sus tokens
No documentado para caja
Adoptar: desactivar una terminal desactiva y revoca sus dispositivos y cierra sus sesiones.
Cambio de tienda/sucursal
Solo revocado e inactivo, sin caja abierta, sin eventos pendientes, borrado transaccional local
No existe reasignación
Adoptar las guardas, adaptadas a sucursal/caja y a outbox local. Ver §8.
Offline
Verificador local de PIN con PBKDF2, 120,000 iteraciones, sal 16 bytes
No hay verificador offline de PIN; el servidor es local por sucursal
No implementar el verificador offline de PIN en el navegador en esta propuesta. El POS opera contra el servidor local, no contra un backend remoto; guardar un verificador de PIN en IndexedDB no equivale a flutter_secure_storage. Queda como tema abierto, no como requisito.
Admin
Generar código por caja, listar códigos vigentes, revocar
Listar/filtrar, alta, generar código, suspender, reactivar, revocar, protección contra revocar la PC propia
Añadir lo que falta: reasignar nombre/tipo, listar por sucursal, historial por PC. Ver §6.
5. Definición propuesta
5.1 Principios
Nota sobre el término: en esta propuesta terminal_id sustituye a caja_id. Una terminal es el dispositivo/puesto autorizado que tendrá acceso al sistema. No hay que confundirlo con “caja abierta”, que sigue refiriéndose al turno de caja sin corte.
Dos candados separados: persona y dispositivo. Ninguno sustituye al otro.
La identidad del dispositivo es criptográfica (firma), no un nombre, una IP, una MAC ni una cookie.
Un dispositivo autorizado pertenece a una sucursal y a una terminal en un momento dado.
Una PC autorizada no opera solo por estar en la red de la sucursal.
La revocación es inmediata y visible: revocar cierra sesiones y bloquea el siguiente uso.
Cerrar sesión no revoca el dispositivo.
Todo cambio de asignación exige que no haya caja abierta ni trabajo pendiente sin sincronizar.
No se guarda en claro ningún código, desafío ni secreto. Solo hashes SHA-256 de códigos y desafíos, y solo la clave pública en el servidor.
La autorización es por instalación de navegador (nivel 1). No se promete autorización por máquina física en esta propuesta. La fase 2 con DPAPI/TPM o certificado de cliente queda fuera, porque fue presentada y no aprobada.
5.2 Entidades (adaptación a MySQL, reutilizando lo que existe)
No crear una tabla paralela authorized_devices sin justificarlo. Reutilizar syn_dispositivo y añadir lo que falta con migraciones, siguiendo la convención de database/migrations.
syn_dispositivo — se conserva y se amplía:
Campo
Tipo / regla
id
Identificador actual del dispositivo, el que viaja en X-Dispositivo. No es secreto.
installation_id
Nuevo. UUID v7, único, generado por el navegador en el primer uso. Es el ID lógico estable de la instalación, atado al par de claves. Se usa en activación y en login, y la app lo compara con su identidad local; si difiere, error de conflicto.
clave_publica_jwk
Clave pública ECDSA P-256 en JWK. Ya existe.
sucursal_id
Sucursal a la que pertenece. Ya existe.
terminal_id
Nuevo, obligatorio tras la activación. Terminal asignada. Debe existir y estar activa.
nombre
Nombre descriptivo de la PC. Ya existe; añadir edición desde Administración.
tipo
Tipo de PC (administracion, caja, etc.). Ya existe; añadir edición desde Administración.
plataforma
Nuevo, opcional al activar. web en la PWA; se guarda navegador y version_app si se conocen, sin inventar valores. No usarlo como identidad.
estado
pendiente, activa, suspendida, revocada. Ya existe.
registrado_en, ultima_actividad_en, revocado_en
Fechas. Ya existe última actividad; añadir revocación si falta.
ultima_version_app
Última versión vista. Opcional, informativa.
syn_autorizacion_vinculo — nueva, equivalente a device_link_authorizations:
Campo
Regla
id
Identificador propio.
organizacion_id, sucursal_id, terminal_id
La terminal para la que se genera el código. terminal_id debe existir y estar activa al generar y al consumir.
creado_por_usuario_id
Administrador que lo generó.
codigo_hash
SHA-256 del código sin guiones, único. El código en claro solo se devuelve al panel al crearlo, una vez.
pista
Últimos 4 caracteres del código, para listarlo sin exponerlo.
vence_en
Fecha de vencimiento, 15 minutos desde la creación.
usado_en
Nulo hasta consumirlo.
revocado_en
Nulo hasta revocarlo.
dispositivo_id
Dispositivo que lo consumió, nulo hasta consumirlo.
syn_sesion / sesiones existentes — sin cambio de esquema salvo lo necesario:
Al revocar un dispositivo, además del 403 en la siguiente petición, se cierran/eliminan sus sesiones activas. Documentar en qué tabla se registra eso hoy y no inventar una nueva si ya existe.
5.3 Flujo 1 — Generar código de vinculación (administrador)
El administrador entra en Administración → PCs, selecciona una terminal activa de una sucursal y genera el código.
El servidor crea un código de 8 dígitos, un solo uso, 15 minutos.
Guarda solo codigo_hash (SHA-256 sin guiones), pista (últimos 4), organización, sucursal, terminal y creador, y vence_en.
El panel muestra el código una vez, con opción de mostrarlo como código de barras si la pantalla lo soporta. En la lista de autorizaciones vigentes solo se muestra la pista, nunca el código completo.
La creación del código no requiere que el usuario del POS inicie sesión. El código vigente es el elemento que autoriza que una instalación se vincule a esa terminal.
5.4 Flujo 2 — Vincular instalación y terminal (consumo del código)
Equivalente adaptado de POST /device-links/consume a POST /api/v1/syn/activacion.
Entrada:
{
  "codigo": "12345678",
  "installation_id": "<uuid-v7-local>",
  "nombre": "Caja 2",
  "plataforma": "web",
  "navegador": "Edge",
  "version_app": "0.0.0-ci.688"
}
La app obtiene nombre, plataforma, navegador y versión automáticamente cuando puede. La persona proporciona únicamente el código.
El servidor, dentro de una transacción y con bloqueo de fila sobre la autorización y sobre el dispositivo si ya existe:
Valida que existan código, instalación, nombre y plataforma; limita sus longitudes.
Normaliza el código (quita caracteres no alfanuméricos, mayúsculas si aplica) y calcula SHA-256.
Busca la autorización por ese hash con bloqueo de fila, para que dos solicitudes concurrentes no consuman el mismo código.
Responde 422 si la autorización no existe, ya fue usada, fue revocada, expiró, la sucursal está inactiva o la terminal está inactiva.
Busca por installation_id un dispositivo existente y bloquea su fila.
Si esa instalación ya pertenece a otra terminal, solo permite moverla cuando se cumplan todas las guardas de la §8. Si no se cumplen, 422 con motivo claro.
Crea o actualiza el dispositivo, lo asigna a la terminal indicada por el código, lo activa, quita su marca de revocación, registra la versión y guarda la clave pública generada por el navegador.
Marca el código como usado con usado_en.
Devuelve sucursal, terminal y dispositivo recién vinculado.
El resultado de este paso es una autorización de instalación para una terminal. No inicia sesión y no entrega un token ni una sesión.
Límite de intentos: aplicar throttle equivalente a 10 intentos por minuto por origen/IP para este endpoint, como en el ejemplo (throttle:10,1), sin usar la IP como identidad del dispositivo.
5.5 Flujo 3 — Inicio de sesión (usuario + dispositivo autorizado)
Se conserva el flujo actual, con las aclaraciones del ejemplo:
{
  "usuario": "cajero1",
  "contrasena": "********",
  "dispositivo": {
    "id": "<id-dispositivo>",
    "installation_id": "<mismo-uuid-v7-local>",
    "desafio": "<base64url>",
    "firma": "<base64url-p1363>"
  }
}
El navegador pide un desafío (POST /syn/desafios, sin sesión). Desafío de 32 bytes aleatorios, un solo uso, 60 segundos, solo se guarda su hash SHA-256.
Firma el texto del desafío con la clave privada (ECDSA P-256, SHA-256, P1363, base64url).
El servidor verifica: usuario existe y está activo, contraseña correcta, dispositivo existe, está activa, no revocado, su terminal está activa y pertenece a la misma sucursal que el usuario.
Errores:
Usuario o contraseña incorrectos: 401, como hoy.
Dispositivo no autorizado: 403 core.sesion.dispositivo_no_autorizado, con motivo suspendida, revocada o no-reconocida.
Demasiados desafíos: 429, con mensaje propio, no genérico.
Bloqueo por intentos fallidos: se conserva la política actual, 5 fallos seguidos = bloqueo 15 minutos, 3er bloqueo del día = bloqueado hasta que un administrador libere. No se adopta el bloqueo de 5 minutos del ejemplo.
Si todo es válido: reinicia intentos fallidos, actualiza ultima_actividad_en y versión, cierra sesiones previas del mismo usuario para ese dispositivo si así lo hace hoy, y crea la sesión con su vencimiento actual (acceso 15 minutos, renovación hasta 10 horas desde el inicio).
La respuesta incluye usuario, rol, sucursal, terminal, ID de dispositivo e installation_id. La app compara el installation_id de la respuesta con su identidad local; si son distintos, cancela con error de conflicto.
No se adopta el PIN de 4 dígitos como credencial principal del POS. La refaccionaria ya tiene política de contraseña de 4 a 8 caracteres (IT-015). Cambiar a PIN sería un cambio de autenticación de usuario, no de dispositivos, y no está en el alcance de esta propuesta.
5.6 Uso posterior y verificación en cada petición
Se conserva y se hace explícito:
Cada petición con sesión lleva X-Dispositivo con el ID del dispositivo.
El servidor comprueba que sea el dispositivo de la sesión, que siga activa, que su terminal siga activa y en la sucursal del usuario.
Si falla, 403 con el mensaje “El dispositivo ya no está autorizado”, con motivo cuando se conozca.
Al revocar un dispositivo, además del 403 en la siguiente petición, se cierran sus sesiones activas, como en el ejemplo con los tokens mobile:<deviceId>.
5.7 Revocación, suspensión y cierre de sesión
Revocar desde Administración → PCs: estado revocada, registra revocado_en, cierra sesiones activas de ese dispositivo.
Suspender: estado suspendida, sin borrar la vinculación. Reactivar vuelve a activa si la terminal sigue activa.
Se puede autorizar otra vez un dispositivo revocado, pero no si la terminal a la que está asignado permanece inactiva.
Desactivar una terminal desactiva y revoca todos sus dispositivos y cierra sus sesiones.
Cerrar sesión: borra la sesión en servidor y localmente. No revoca el dispositivo. La instalación sigue vinculada y puede iniciar sesión de nuevo si cumple las demás validaciones.
Protección existente: no permitir revocar la PC propia desde la que se administra, salvo que el administrador lo confirme explícitamente y quede registrado.
5.8 Cambio de sucursal o de terminal para una misma instalación
Adaptación de la §8 del ejemplo, con guardas en servidor y en cliente:
En el servidor, para mover una instalación a otra terminal o sucursal se exige todo esto:
El dispositivo está revocado e inactivo, o el administrador lo revoca como parte del movimiento y queda registrado quién lo hizo.
No tiene una caja abierta (turno sin corte).
No tiene eventos pendientes sin sincronizar / sin aplicar, y cuenta con confirmación de outbox vacío cuando aplique.
La terminal destino existe, está activa y pertenece a la sucursal destino.
En el cliente, antes de cambiar, se exige no tener eventos pendientes ni caja local abierta. Si puede cambiar, borra transaccionalmente los datos locales que dependen de la sucursal/caja anterior (conflictos, colas, ventas, compras, productos, inventario, usuarios en caché y ajustes locales, según lo que aplique en la PWA), limpia la asociación local y fuerza una sincronización/inicio inicial.
Si no se cumplen las guardas, el movimiento se rechaza con 422 y motivo claro, y no se borra nada local.
5.9 Administración — lo que falta hoy y se añade
Reasignar nombre y tipo de una PC desde Administración → PCs.
Listar PCs por sucursal, además del filtro actual por estado y tipo.
Historial de accesos por PC, además del historial por usuario que ya existe: activaciones, inicios de sesión, suspensiones, reactivaciones, revocaciones y reasignaciones, con fecha, usuario administrador y motivo cuando aplique.
Lista de códigos vigentes con solo la pista (últimos 4), terminal, sucursal, creador y vencimiento, y opción de revocar un código antes de que se use.
Pantalla de activación mejorada (fase 0, ver §6): explicar que la autorización es por navegador, perfil y dirección, mostrar cuál es la dirección habitual de la sucursal y qué hacer si se cambió de navegador o de dirección.
6. Plan por fases
Fase 0 — UX y origen canónico (sin cambio de esquema)
Objetivo: que el comportamiento actual deje de parecer un error, sin tocar la seguridad.
Pantalla “Activar esta computadora”: explicar que la autorización es por navegador, perfil y dirección, mostrar la dirección habitual de la sucursal y decir que cambiar de navegador o de dirección crea otra instalación que debe activarse.
Inicio de sesión: mostrar el motivo real del 403 (suspendida, revocada, no-reconocida) y el mensaje propio del 429, en vez del texto genérico.
Pedir almacenamiento persistente en el navegador (navigator.storage.persist()) para reducir el riesgo de que IndexedDB se desaloje por falta de disco.
Definir y comunicar una sola dirección canónica por sucursal para operar (por ejemplo, la IP o el nombre local que se dio en -Direccion al instalar), y no mezclar localhost con la IP en el uso diario. Verificar que la IP 11.254.29.90 esté cubierta por el certificado, como advierte el documento del 8-dic.
Criterio: con la misma instalación de navegador y la misma dirección canónica, cerrar y reabrir no pide código; cambiar de navegador o de dirección pide código y lo explica.
Fase 1 — Vinculación a terminal (el cambio central)
Migración: añadir installation_id (UUID v7, único) y terminal_id a syn_dispositivo, y crear syn_autorizacion_vinculo con los campos de la §5.2.
POST /syn/autorizaciones: generar código ligado a una terminal activa, con hash, pista, vencimiento 15 minutos y creador.
POST /syn/activacion: adoptar las guardas de la §5.4, transacción, bloqueo de fila, 422 con motivo, y asignación a terminal.
POST /core/sesiones y renovación: verificar dispositivo, terminal y sucursal, y comparar installation_id.
Revocación: cerrar sesiones activas al revocar, además del 403.
Administración: reasignar nombre/tipo, listar por sucursal, historial por PC, lista de códigos vigentes con pista.
Criterio: una instalación solo opera si está vinculada a una terminal activa; un código solo vincula a la terminal para la que se generó; un código usado, revocado o vencido no vincula.
Fase 2 — Reasignación y cambio de sucursal
Movimiento de instalación a otra terminal/sucursal solo con las guardas de la §5.8.
Desactivar una terminal revoca sus dispositivos y cierra sus sesiones.
Borrado transaccional local al cambiar de sucursal, según la §5.8.
Criterio: no se puede mover una PC con caja abierta ni con trabajo pendiente, y el movimiento queda en el historial por PC.
Fase 3 — Fuera de esta propuesta (no aprobada)
Servicio local Windows con DPAPI/TPM para guardar la clave privada fuera del navegador.
Certificado de cliente como identidad de máquina.
Verificador offline de PIN en el navegador.
Estas tres quedaron presentadas y no aprobadas. No se implementan aquí. Si Ortega las aprueba después, se redacta una propuesta aparte.
7. Lo que expresamente no se adopta del ejemplo, y por qué
No se adopta
Motivo
UUID installationId como única prueba de identidad
Cualquiera que copie el UUID podría suplantar la instalación. La firma ECDSA ya existente es más fuerte.
PIN de 4 dígitos como login principal
El POS ya tiene contraseña de 4 a 8 caracteres con política IT-015. Cambiarlo es otro proyecto.
Token Laravel Sanctum mobile:<deviceId>
No existe Sanctum en ASP.NET Core. Se conserva la sesión actual, con cierre de sesiones al revocar.
Verificador offline de PIN en el navegador con PBKDF2
flutter_secure_storage no equivale a IndexedDB. El servidor es local por sucursal; no se añade un verificador de PIN en el navegador en esta propuesta.
Plataformas ios / android como únicas
La refaccionaria opera en PWA web. Se guarda web y, si se conoce, navegador y versión, sin inventar plataforma móvil.
Bloqueo de 5 minutos por 5 PIN fallidos
La política actual es más estricta (15 minutos, 3er bloqueo del día hasta liberación por administrador). Se conserva.
8. Pruebas exigidas
Por ser autenticación y autorización, es trabajo complejo: lleva pruebas de integración, no solo que compile. Adaptación de las pruebas del ejemplo (§10):
Vinculación:
Un código se usa una sola vez.
Un código vincula la instalación a la sucursal exacta de la autorización.
Un código vincula la instalación a la terminal exacta de la autorización.
Un código vencido, revocado o ya usado no vincula (422).
Un código para una terminal inactiva no vincula.
Dos consumos concurrentes del mismo código no crean dos vinculaciones.
Autenticación:
Un usuario activo puede iniciar sesión desde un dispositivo autorizado y vinculado a su terminal.
Un dispositivo no autorizado, suspendido o revocado es rechazado con 403 y motivo.
Un dispositivo de otra sucursal es rechazado.
Una firma inválida o un desafío vencido/reutilizado es rechazado.
Cerrar sesión no revoca el dispositivo; revocar el dispositivo cierra sus sesiones.
Administración y movimiento:
Revocar impide nuevos logins y el uso de sesiones existentes.
Desactivar una terminal revoca sus dispositivos.
Mover una instalación con caja abierta o trabajo pendiente es rechazado y no borra datos locales.
El historial por PC registra activación, suspensión, reactivación, revocación y reasignación.
9. Riesgos y decisiones que debe tomar Ortega
Dirección canónica por sucursal: ¿se opera siempre por la IP/nombre local dado en -Direccion, o se mantiene localhost como alternativa? Mezclarlas crea instalaciones duplicadas.
Terminal obligatoria en activación: a partir de la fase 1, toda PC nueva debe activarse contra una terminal. Las PCs ya activadas sin terminal deberán vincularse a una antes de operar, o se les da un periodo de gracia documentado. Ortega debe elegir.
Fase 2 con DPAPI/TPM: sigue sin aprobarse. Sin ella, cambiar de navegador seguirá pidiendo activación, aunque la pantalla ya lo explique.
Verificador offline de PIN: no se implementa en esta propuesta. Si el POS debe desbloquearse sin conexión al servidor local, es un diseño aparte con sus propios riesgos.
IP 11.254.29.90: no es de un rango local privado. Verificar que el certificado de la instalación la cubre, como advierte el documento del 8-dic.
10. Entregables para Claude
Informe corto antes de tocar código: qué verificó en el código actual frente a esta propuesta y qué cambia si el código difiere de c353f1b7.
Migraciones, cambios en syn_dispositivo y syn_autorizacion_vinculo, rutas y pantallas de Administración → PCs, por fases 0, 1 y 2, en ese orden.
Pruebas de integración de la §8, y que no se rompan las pruebas existentes de posesión y canal (PosesionYCanalPruebas.cs).
Verificación manual en la laptop de ensayo, en orden: activar una vez, cerrar y reabrir, entrar por la dirección canónica, cambiar de navegador, revocar/suspender, reasignar a otra terminal, y desactivar una terminal.
