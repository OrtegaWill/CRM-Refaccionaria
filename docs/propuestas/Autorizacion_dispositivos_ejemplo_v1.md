# Autenticación y vinculación de dispositivos

Este documento describe la implementación existente de autenticación de
dispositivos móviles. No propone cambios ni añade comportamiento que no esté
en el código.

La autenticación está dividida en dos pasos independientes:

1. Un administrador autoriza o vincula una instalación física a una caja (PC, dispositivo movil, etc).
2. Un usuario inicia sesión con su PIN desde esa instalación ya autorizada.

## 1. Identidad local del dispositivo

En el primer uso, la aplicación crea una única identidad local. Incluye:

- `installationId`: un UUID v7.
- Campos inicialmente vacíos para sucursal, dispositivo, caja y usuario activo.

La identidad se guarda en la tabla local `local_device_identities`. El mismo
`installationId` se usa al vincular un dispositivo y en cada inicio de sesión.

La aplicación no usa en este flujo un identificador de hardware ni uno del
sistema operativo. La identidad del dispositivo es el UUID generado por la
propia aplicación.

## 2. Generación administrativa del código de vinculación

Desde el panel web, un administrador selecciona una caja activa y genera un
código de un solo uso.

El servidor crea un código con el formato `XXXX-XXXX`; genera dos segmentos
aleatorios de cuatro caracteres y los convierte a mayúsculas. Del código se
guarda lo siguiente:

- El hash SHA-256 del código sin guiones. El código en texto plano solo se
  devuelve al panel al crearlo.
- Una pista de visualización con los últimos cuatro caracteres.
- La organización, tienda, caja y usuario administrador que lo creó.
- La fecha de vencimiento, fijada a 15 minutos.
- Los campos `used_at` y `revoked_at`, inicialmente sin valor.

La interfaz administrativa presenta el código, puede mostrarlo como código de
barras y lista únicamente la pista del código para las autorizaciones aún
vigentes.

La creación de un código no requiere que el usuario móvil inicie sesión. El
código vigente es el elemento que autoriza que una instalación se vincule.

## 3. Consumo del código: vincular dispositivo y caja

La aplicación permite capturar o escanear el código. Después llama al endpoint
`POST /api/v1/device-links/consume` con un cuerpo como este:

```json
{
  "code": "ABCD-1234",
  "installation_id": "<uuid-local>",
  "name": "iPhone / iPad | Android",
  "platform": "ios | android",
  "app_version": "versión+build"
}
```

La aplicación obtiene el nombre, la plataforma y la versión automáticamente.
La persona proporciona únicamente el código. Para iOS usa el nombre `iPhone /
iPad`; para otros casos usa `Android`. La plataforma enviada es `ios` o
`android`.

El endpoint usa el límite `throttle:10,1` y realiza el procedimiento dentro de
una transacción:

1. Valida que existan el código, la instalación, el nombre y la plataforma;
   limita sus longitudes y admite solo `ios` o `android` como plataforma.
2. Normaliza el código eliminando caracteres no alfanuméricos y convirtiéndolo
   a mayúsculas; después calcula SHA-256.
3. Busca la autorización por ese hash y aplica un bloqueo de fila
   (`lockForUpdate`), con lo que dos solicitudes concurrentes no pueden
   consumir el mismo código a la vez.
4. Responde con `422` si la autorización no existe, ya fue usada, fue
   revocada, expiró, la tienda está inactiva o la caja está inactiva.
5. Busca por `installation_id` un dispositivo existente y también bloquea su
   fila.
6. Si esa instalación ya pertenece a otra caja, solo permite moverla cuando:
   - el dispositivo está revocado e inactivo;
   - no conserva una caja abierta;
   - reporta cero eventos pendientes y cuenta con un
     `last_outbox_empty_at`.
7. Crea o actualiza el registro del dispositivo, lo asigna a la caja indicada
   por el código, lo activa, elimina su marca de revocación, registra la
   versión y marca `is_system` como falso.
8. Marca el código como usado mediante `used_at`.
9. Devuelve los datos de la tienda, la caja y el dispositivo recién vinculado.

El resultado de este paso es una autorización de instalación para una caja. No
inicia sesión y no entrega un token.

## 4. Inicio de sesión: usuario, PIN e instalación autorizada

Una vez vinculado el dispositivo, la aplicación realiza una petición a
`POST /api/v1/auth/login`:

```json
{
  "username": "cajero1",
  "pin": "4826",
  "device_installation_id": "<mismo uuid-local>",
  "app_version": "versión+build"
}
```

El servidor procesa la solicitud así:

1. Normaliza el nombre de usuario a minúsculas.
2. Comprueba que el usuario exista, esté activo y que su tienda esté activa.
   Si no se cumple, responde como credenciales inválidas (`422`).
3. Si `locked_until` aún está en el futuro, responde `429`, con
   `retry_after_seconds`.
4. Verifica el PIN, que debe tener exactamente cuatro dígitos.
5. Cuando el PIN falla, incrementa `failed_pin_attempts`. Con la configuración
   predeterminada, el quinto error bloquea al usuario durante cinco minutos.
6. Busca el dispositivo por `device_installation_id`.
7. Responde `403` si no existe, está inactivo, fue revocado, su caja está
   inactiva o la caja pertenece a otra tienda distinta a la del usuario.
8. Cuando todas las comprobaciones son válidas:
   - reinicia el conteo de intentos fallidos y elimina el bloqueo;
   - actualiza `last_seen_at` y la versión de la aplicación;
   - elimina el token previo del mismo usuario para ese dispositivo;
   - crea un token Laravel Sanctum con las capacidades del rol del usuario y
     una fecha de vencimiento.

El token se denomina `mobile:<deviceId>`. El vencimiento predeterminado es de
12 horas; también son configurables el máximo de intentos de PIN y los minutos
de bloqueo.

La respuesta incluye:

- El token y el tipo `Bearer`.
- El vencimiento expresado en UTC.
- El usuario, su rol y sus capacidades.
- Datos de tienda.
- Datos de la caja.
- El ID de dispositivo y su `installation_id`.

La aplicación compara el `installation_id` de la respuesta con su identidad
local. Si son distintos, cancela el proceso con un error de conflicto.

## 5. Datos persistidos por la aplicación después del login

Tras un inicio de sesión correcto, la aplicación:

- Guarda el token y los metadatos de sesión en `flutter_secure_storage`.
- Actualiza la identidad local con la tienda, el ID remoto del dispositivo, la
  caja y el usuario activo.
- Guarda en caché el usuario y los datos del perfil de tienda.
- Crea un verificador local del PIN para desbloqueo sin conexión.
- Solicita una sincronización de manera asíncrona.

El PIN no se almacena directamente. El verificador offline usa
PBKDF2-HMAC-SHA256 con 120,000 iteraciones predeterminadas, una sal aleatoria
de 16 bytes y comparación de digest en tiempo constante. Se asocia a un único
`userId` y también se almacena con `flutter_secure_storage`.

La aplicación habilita los módulos según el rol activo y la existencia del
verificador local. Sin usuario local activo con verificador, solo deja
disponible el módulo de configuración y sincronización; POS, productos,
compras y caja no se habilitan.

## 6. Uso posterior del token y verificación de dispositivo

La validación de Sanctum no es la única comprobación antes de sincronizar. El
servidor realiza estas verificaciones adicionales:

1. Lee el nombre del token actual y comprueba que comience con `mobile:`.
2. Extrae de ese nombre el ID del dispositivo.
3. Carga el dispositivo y su caja.
4. Confirma que el dispositivo exista, esté activo, no esté revocado, que su
   caja esté activa y que la caja siga en la tienda del usuario del token.

Si una de esas validaciones falla, el servidor responde `403` con el mensaje
`El dispositivo ya no está autorizado.`

Por ello, revocar un dispositivo impide tanto nuevos inicios de sesión como el
uso posterior de tokens existentes para sincronizar.

## 7. Revocación y cierre de sesión

En el panel administrativo, revocar un dispositivo:

- Asigna `false` a `is_active`.
- Registra `revoked_at`.
- Elimina los tokens Sanctum cuyo nombre sea `mobile:<deviceId>`.

Un dispositivo puede autorizarse otra vez, pero no si la caja a la que está
asignado permanece inactiva.

Desactivar una caja desactiva y revoca todos sus dispositivos, y elimina los
tokens móviles asociados.

Cuando la aplicación ejecuta el cierre de sesión:

- Intenta borrar el token actual en el servidor.
- Borra la sesión almacenada localmente incluso si la llamada al servidor falla.
- Borra el verificador offline y el usuario local activo.

Cerrar sesión no revoca el dispositivo: la instalación sigue vinculada y puede
iniciar sesión de nuevo si cumple las demás validaciones.

## 8. Cambio de tienda

El cambio de tienda para una misma instalación está protegido tanto en el
servidor como en la aplicación.

En el servidor se exige que el dispositivo esté revocado e inactivo, que no
tenga una caja abierta y que todos sus eventos estén sincronizados antes de
reasignarlo a otra caja.

En el cliente se exige no tener eventos pendientes ni caja local abierta. Si
puede cambiar de tienda, borra transaccionalmente los conflictos y colas de
sincronización, ventas, compras, productos, inventario, usuarios cacheados y
ajustes locales. Después limpia la asociación local a tienda/dispositivo/caja
y fuerza una sincronización inicial.

## 9. Entidades requeridas

| Entidad | Datos funcionales |
| --- | --- |
| `devices` | `id`, `installation_id` único, `register_id`, nombre, plataforma, versión, estado activo, fechas de activación, última vista y revocación, estado de eventos pendientes |
| `device_link_authorizations` | Organización, tienda, caja, creador, `code_hash` único, pista visible, vencimiento, uso y revocación |
| `registers` | Tienda, código, nombre y estado activo |
| `users` | Tienda, usuario, hash de PIN, estado activo, intentos fallidos y bloqueo temporal |
| Tokens | Usuario, nombre `mobile:<deviceId>`, capacidades y vencimiento |

## 10. Comportamientos cubiertos por pruebas

La prueba de integración de vinculación confirma que un código:

- se usa una sola vez;
- vincula la instalación a la tienda exacta de la autorización;
- vincula la instalación a la caja exacta de la autorización;
- deja el dispositivo activo.

Las pruebas de autenticación confirman, entre otros comportamientos, que un
cajero activo puede iniciar sesión desde un dispositivo autorizado, que el PIN
debe tener cuatro dígitos, que cinco PIN incorrectos bloquean temporalmente al
usuario y que un dispositivo de otra tienda es rechazado.
