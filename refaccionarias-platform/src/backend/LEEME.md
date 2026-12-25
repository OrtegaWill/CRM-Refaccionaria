# Servidor de sucursal (backend)

ASP.NET Core sobre .NET 10 y MySQL 8.4. Acceso a datos con Entity Framework Core 10.0.15 y el proveedor `Microting.EntityFrameworkCore.MySql` 10.0.14 (MIT, sobre MySqlConnector 2.6.2; ADR-014). Solución `Plataforma.sln`, espacios de nombres `Plataforma.*`. Código, nombres y comentarios en español. Nada depende de un sistema operativo: los comandos son los mismos en Linux, macOS y Windows (cambia solo cómo se cargan las variables, abajo).

## Requisitos

- SDK de .NET **10.0.404** o un parche posterior de la misma versión (lo fija `global.json`). Verifique con `dotnet --version` desde esta carpeta.
- Docker, con Compose, para el MySQL de desarrollo y para las pruebas de integración.

## Levantar el servidor

Desde `refaccionarias-platform/src/backend`:

```bash
# 1. Variables: copie el ejemplo y, si quiere, cambie la contraseña (en las dos partes donde aparece). El ejemplo fija
#    ASPNETCORE_ENVIRONMENT=Development, que el servidor necesita mientras use la terminal de desarrollo (ver Configuración).
cp desarrollo/.env.ejemplo desarrollo/.env

# 2. MySQL de desarrollo en contenedor (espera a que esté sano).
docker compose --env-file desarrollo/.env -f desarrollo/docker-compose.yml up -d --wait

# 3. Cargue las variables en su terminal.
set -a; . desarrollo/.env; set +a            # bash o zsh
# PowerShell:
#   Get-Content desarrollo/.env | Where-Object { $_ -match '^[^#].*=' } | ForEach-Object { $n,$v = $_ -split '=',2; Set-Item "env:$n" $v.Trim("'") }

# 4. Arranque. Aplica las migraciones y escucha en ASPNETCORE_URLS.
dotnet run --project Anfitrion.Sucursal
```

Compruebe: `curl http://127.0.0.1:5080/api/v1/core/salud` devuelve `{"estado":"ok","servidor":"ok","baseDatos":"ok"}`.
Con la base detenida (`docker compose --env-file desarrollo/.env -f desarrollo/docker-compose.yml stop`) devuelve `"estado":"degradado"`.

Cada respuesta trae el encabezado `X-Correlacion` (el que usted envíe, si es válido, o uno nuevo).

Para apagar: `Ctrl+C` en el servidor y `docker compose --env-file desarrollo/.env -f desarrollo/docker-compose.yml down` (agregue `-v` para borrar los datos).

## Configuración (variables de entorno)

| Variable | Qué es |
|---|---|
| `Plataforma__BaseDatos__CadenaConexion` | Cadena de conexión a MySQL. Obligatoria. No lleve `GuidFormat`: el código agrega `GuidFormat=Binary16` (identificador en `BINARY(16)`, orden de tiempo). Con otro formato u `OldGuids=true` el servidor no arranca. |
| `Plataforma__Migraciones__Ruta` | Carpeta con una subcarpeta por módulo (`database/migrations`). Obligatoria y debe existir. Una ruta relativa se toma desde la raíz de contenido del anfitrión (con `dotnet run --project Anfitrion.Sucursal`, la carpeta `Anfitrion.Sucursal`; por eso el ejemplo usa `../../../database/migrations`), no desde el directorio de trabajo. También admite una ruta absoluta. |
| `Plataforma__Migraciones__EjecutarAlArrancar` | `true` por omisión. Con `false`, en desarrollo y pruebas el servidor no toca la base; **en producción solo verifica** que todas las migraciones estén aplicadas y con la misma huella, y no arranca si falta alguna o si una cambió (ADR-014 D5). |
| `Plataforma__Migraciones__ReintentosDeConexion` | Intentos totales de conexión con MySQL al arrancar, para esperar a que la base responda en lugar de abortar (DEC-063). Por omisión 10. Solo se reintentan los fallos de conexión transitorios; una contraseña mala falla al instante. |
| `Plataforma__Migraciones__EsperaEntreReintentosSegundos` | Segundos entre un intento y el siguiente. Por omisión 3. |
| `ASPNETCORE_URLS` | Dirección y puerto de escucha. |
| `ASPNETCORE_ENVIRONMENT` | Entorno. `Development` y `Pruebas` habilitan la terminal de desarrollo (ver abajo) y **jamás deben usarse en un servidor real**: quien conozca el token fijo abre sesión como terminal reconocida. Cualquier otro valor, o ninguno, se trata como producción. |
| `Plataforma__Sesion__VidaAccesoMinutos` | Vida de cada token de acceso. Por omisión 15: un token copiado sirve poco tiempo (IT-015, opción B). Se renueva hasta el tope de la sesión. |
| `Plataforma__Sesion__VidaRenovacionMinutos` | Tope de la sesión completa, contado desde que se abre (el `renovacionVenceEn` que ve el cliente). Por omisión 600: diez horas (DEC-085). Ninguna renovación lo extiende. No puede ser menor que la vida del acceso. |
| `Plataforma__Sesion__BloqueoMinutos` | Minutos de bloqueo temporal tras los fallos seguidos. Por omisión 15 (DEC-085). |
| `Plataforma__Sesion__IntentosMaximos` | Fallos de contraseña seguidos que producen un bloqueo. Por omisión 5. Un acceso correcto reinicia el contador. |
| `Plataforma__Sesion__BloqueosPorDia` | Bloqueos en un mismo día (de la zona horaria de la empresa) que dejan la cuenta bloqueada hasta que un administrador la libere. Por omisión 3. |
| `Plataforma__Sesion__VigenciaTemporalHoras` | Horas que dura una contraseña temporal, la del alta y la del restablecimiento. Por omisión 48. |
| `Plataforma__Sesion__LongitudMinimaContrasena` | Largo mínimo de una contraseña nueva. Por omisión 4 (DEC-085). |
| `Plataforma__Sesion__LongitudMaximaContrasena` | Largo máximo de una contraseña nueva. Por omisión 8 (DEC-085); nunca más de 200. La contraseña temporal generada tiene 8 caracteres, así que el máximo no debe ser menor que 8. |
| `Plataforma__Sesion__IteracionesContrasena` | Iteraciones de PBKDF2-HMAC-SHA256 con las que se derivan las contraseñas nuevas. Por omisión 600000; entre 1000 y 10000000. Las pruebas la bajan a 1000. Las contraseñas ya guardadas conservan las suyas. |
| `Plataforma__Sesion__RechazosPorVentana` | Intentos de acceso rechazados que una terminal puede dejar escritos en cada ventana de tiempo (IT-005, m1). Pasado el tope el intento se responde igual y no se escribe. Valor de prueba: 20. Las terminales que no se reconocen comparten un solo cupo. |
| `Plataforma__Sesion__VentanaDeRechazosSegundos` | Largo de esa ventana, en segundos. Valor de prueba: 60. |
| `Plataforma__Dispositivo__Desarrollo__Token` | Token fijo de la terminal de desarrollo, de al menos 32 caracteres. Sin él, nadie se reconoce. |
| `Plataforma__Dispositivo__Desarrollo__SucursalId` | Sucursal (que debe existir) a la que se asocia esa terminal. Obligatoria si hay token. |
| `Plataforma__Dispositivo__Desarrollo__DispositivoId` | Identificador con el que esa terminal queda en las columnas de origen. Obligatorio si hay token. |

El servidor **no arranca** si: falta alguna de las dos obligatorias; una ruta no declara su permiso (o su marca "sin sesión"); la declaración de módulos tiene un ciclo; la cadena de conexión pide un formato de identificador distinto de `Binary16`; la carpeta de migraciones no existe; una migración ya aplicada fue modificada; algún valor de `Plataforma__Sesion__*` está fuera de rango; la terminal de desarrollo tiene token pero le falta sucursal o dispositivo; o, **fuera de `Development` y `Pruebas`**, hay registrada una implementación de `IVerificadorDispositivo` que se declara de desarrollo o no hay ninguna (SYN registra la real). El motivo sale en el registro.

## Política de acceso (IT-015)

Contraseña: de 4 a 8 caracteres, sin exigir caracteres especiales, sin contener el nombre de acceso (sin distinguir mayúsculas), fuera de la lista de contraseñas comunes y distinta de la actual y de la anterior (la comparación usa la derivación guardada, nunca la contraseña en claro). El error es `422 core.usuario.contrasena_no_cumple_politica`, con un detalle por regla incumplida (`largo`, `contiene-usuario`, `comun`, `repetida`).

**Lista de contraseñas comunes** (`Modulos/Core/Core.Dominio/contrasenas-comunes.txt`, recurso incrustado, unas 1,050 entradas de 4 a 8 caracteres):

| Parte | Fuente | Licencia |
|---|---|---|
| Primeras 158 entradas (español y términos del negocio) | Lista propia del proyecto, armada a mano | Sin material de terceros |
| El resto (inglés) | SecLists, `Passwords/Common-Credentials/10k-most-common.txt`, de Daniel Miessler (https://github.com/danielmiessler/SecLists), tomadas en su orden las de 4 a 8 caracteres | MIT |

El texto completo de la licencia MIT de SecLists, con su aviso de copyright, está en `AVISOS-DE-TERCEROS.md`. Ninguna fuente es GPL. Para ampliarla basta agregar líneas (una por línea, en minúsculas; `#` abre un comentario) y anotar aquí su fuente y su licencia.

Bloqueos: cinco fallos seguidos bloquean 15 minutos; el tercer bloqueo del mismo día (en la zona horaria de la empresa) deja la cuenta en estado `bloqueado` hasta que un administrador use `POST /core/usuarios/{id}/desbloquear` o restablezca la contraseña. Cada bloqueo deja una fila propia en el historial de accesos (`core_sesion`, estado `rechazada`, motivo `bloqueo_temporal_aplicado` o `bloqueo_exige_administrador`), con el usuario, la hora y la terminal.

Contraseña temporal: la del alta y la del restablecimiento (`POST /core/usuarios/{id}/restablecer-contrasena`) obligan a cambiarla y vencen a las 48 horas; vencida, el inicio de sesión responde el 401 de siempre y solo el administrador puede restablecerla otra vez.

Alcance de las asignaciones: quien asigna no concede un alcance mayor que el suyo (`422 core.asignacion.alcance_excede_el_propio`). Por la API ese error no se alcanza —administrar usuarios exige alcance de toda la empresa (DEC-099, punto 8), que cubre cualquier alcance de la empresa, y un alcance de organización responde antes `core.asignacion.fuera_de_la_empresa`—; queda como defensa interna del caso de uso, que prueba `AC_IT015_5` llamándolo directo.

Sesión: el acceso dura 15 minutos y se renueva hasta un tope de 10 horas contadas desde el inicio de sesión; la renovación no extiende el tope.

## Terminales autorizadas (SYN, IT-018)

SPEC-SYN-001 y ADR-016. Cada PC genera su par de claves ECDSA P-256 (la privada no sale del navegador); el servidor guarda solo la clave pública en JWK (`syn_dispositivo`) y de los códigos y desafíos solo su resumen SHA-256.

- **Rutas** (`/api/v1/syn`): administración de PCs (`syn.dispositivo.administrar`, con alcance de toda la empresa), `POST /activacion` y `POST /desafios` sin sesión, `GET /estado` con sesión. La empresa y la sucursal salen de la sesión; una PC de otra sucursal o empresa responde 404.
- **Prueba de posesión:** `POST /core/sesiones` y `/core/sesiones/renovar` aceptan `dispositivo: { id, desafio, firma }`. El desafío son 32 bytes aleatorios en base64url, de un solo uso y 60 segundos; la firma es ECDSA P-256 con SHA-256 sobre los bytes UTF-8 del texto del desafío, en P1363 y base64url. Cualquier falla es 403 `core.sesion.dispositivo_no_autorizado`, con `motivo` (`suspendida`, `revocada` o `no-reconocida`) si la PC está registrada.
- **Canal:** `X-Dispositivo` lleva el identificador de la PC, que no es secreto y por eso no basta para abrir sesión. En cada petición se comprueba que sea la PC de la sesión y que siga activa (una PC suspendida o revocada recibe 403 en la petición siguiente). La última actividad se registra a lo más cada 5 minutos por PC, sin cambiar la versión.
- **Terminal de desarrollo:** el token fijo de `Plataforma__Dispositivo__Desarrollo__*` solo existe en `Development` y `Pruebas`. En producción no existe y no hace falta registrar ninguna.
- **Permisos por módulo:** cada módulo declara sus permisos en su `ModuloDeclaracion` (código, descripción, si admite límite, si exige alcance de empresa y los roles semilla que lo traen). Al arrancar, después de las migraciones, CORE los da de alta o los actualiza en `core_permiso` sin borrar nada; el identificador de un permiso nuevo sale de su código. Una prueba de arquitectura exige que todo permiso usado en una ruta esté declarado.

### Comandos del servidor

El mismo ejecutable los corre sin abrir el servidor HTTP, sin red y con la misma configuración (variables `Plataforma__*`); funcionan igual en Windows y en Linux. Hacen las verificaciones de arranque (y migran si `EjecutarAlArrancar` es `true`). Códigos de salida: 0 correcto, 1 la regla lo rechazó, 2 uso incorrecto, 3 pide confirmación.

```bash
dotnet Plataforma.Anfitrion.Sucursal.dll codigo-primera-pc --nombre "Caja 1" --tipo caja [--sucursal S1] [--confirmar]
dotnet Plataforma.Anfitrion.Sucursal.dll desbloquear-usuario --nombre-acceso ana
```

- `codigo-primera-pc` registra la PC (estado `pendiente`) y escribe en la consola su código de activación de 8 dígitos (un solo uso, 15 minutos). Con más de una sucursal activa exige `--sucursal`. Si la sucursal ya tiene una PC activa, pide `--confirmar` (sirve para recuperarse si se perdieron todas). El código no se guarda en claro ni va al registro del servidor.
- `desbloquear-usuario` (DEC-101) libera a un usuario bloqueado por intentos o por tres bloqueos en un día, y reinicia sus contadores. No cambia la contraseña ni levanta un bloqueo puesto por un administrador (para eso está la ruta) y deja una fila `desbloqueo_por_comando` en el historial de accesos.

## Compilar, probar y revisar

```bash
dotnet build Plataforma.sln                          # sin advertencias: son errores
dotnet format Plataforma.sln --verify-no-changes     # estilo y formato (análisis estático)
dotnet test Pruebas/Unitarias
dotnet test Pruebas/Arquitectura
dotnet test Pruebas/Integracion                      # necesita Docker: levanta MySQL 8.4 desechable
dotnet test Plataforma.sln                           # todo junto
```

La integración continua (`.github/workflows/backend.yml`) corre lo mismo más la detección de secretos con gitleaks.

**Windows (NFR-COM-02).** El servidor se compila y se prueba también en Windows, pero allí corren solo las pruebas unitarias y de arquitectura: las de integración y de migración necesitan Docker con contenedores Linux (MySQL), que los ejecutores de Windows no traen, y corren solo en Ubuntu (ver el comentario del trabajo `construir-y-probar-windows` en `backend.yml`). El servidor corre con globalización invariante (sin ICU); las zonas horarias IANA de las empresas (`America/Mexico_City`) las resuelve `Plataforma.Compartido.ZonasHorarias`, que recurre a la tabla incorporada de TimeZoneConverter (MIT) cuando el sistema no las conoce, de modo que la zona real de la sucursal funciona igual en Windows y en Linux.

## Estructura

```text
Compartido/             resultado y error, reloj, identificador v7, declaración de módulo y acceso de ruta, conexión y transacción por operación (Datos), ejecutor de migraciones
Anfitrion.Sucursal/     arranque, correlación, formato de error, canal de peticiones (Canal), verificación de rutas, migraciones al arrancar, lista de módulos
Modulos/Core/           Core.Contratos · Core.Dominio · Core.Aplicacion · Core.Infraestructura · Core.Api
Modulos/Sincronizacion/ Sincronizacion.Contratos · .Dominio · .Aplicacion · .Infraestructura · .Api (SYN depende de CORE; CORE usa puertos de Core.Contratos)
Pruebas/Unitarias/      reglas puras
Pruebas/Arquitectura/   fronteras entre módulos y núcleo sin giro (con casos de violación deliberada)
Pruebas/Integracion/    anfitrión en memoria + MySQL desechable; salud, correlación, canal de peticiones, migraciones,
                        conexión compartida, modelo contra esquema, casos de uso y rutas de CORE, aislamiento
desarrollo/             MySQL de desarrollo y variables de ejemplo
```

## Reglas que el código hace cumplir

- **Rutas declaradas una vez (DEC-067).** Una ruta se mapea con `.ConPermiso("modulo.recurso.accion")`, `.ConSesion()` (sesión válida y ningún permiso concreto) o `.SinSesion()`; ese metadato es su única declaración. `ModuloDeclaracion` conserva código, dependencias y permisos, y ya no lista rutas. El verificador de arranque lee las rutas reales y falla si una no lleva el metadato, si queda fuera de `/api/v1/{modulo}`, si no pertenece a un módulo cargado o si usa un permiso que su módulo no declara.
- **Canal de peticiones (IT-011, `arquitectura-core.md` §3).** `Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs` evalúa el acceso declarado de cada ruta en cada petición, en este orden: (1) terminal activa por `X-Dispositivo`, si no 403; (2) sesión válida por `Authorization: Bearer`, si no 401, y con ella se llena `IContextoOperacion` con la empresa y la sucursal de la sesión (nunca las del cliente); (3) la terminal es la de la sesión y está en su sucursal, si no 403; (4) si el usuario debe cambiar su contraseña, solo pasan las rutas `.ConSesion(permiteConCambioDeContrasenaPendiente: true)` (cambiar la contraseña, cerrar sesión, ver los permisos propios), si no 403; (5) módulo habilitado, por `IModulosHabilitados`: hoy deja pasar todo y SPEC-CORE-002 registra la suya, si no 403; (6) permiso, por `IPermisos`, consultado en la base en cada petición y nunca en el token, si no 403. Una ruta `.SinSesion()` no pasa por los pasos 1 a 6: iniciar y renovar sesión verifican ellas mismas la terminal porque dejan el rechazo en el historial de accesos. Lo que no tiene ruta responde 404 y lo que la tiene con otro método, 405, con el formato de error del catálogo. Una prueba recorre todas las rutas reales y exige que ninguna se ejecute sin terminal, sin sesión o sin su permiso.
- **Permisos y roles (IT-011).** `core_permiso` y `core_rol_permiso` (`core/0003`). Un permiso concedido por varios roles se evalúa como la unión de las asignaciones cuyo alcance cubre la sucursal de la sesión; con un límite rige el mayor, y un permiso concedido sin límite por algún rol no tiene tope (`EvaluadorDePermisos`, función pura). Un rol solo vale dentro de su empresa (DEC-080): una asignación se rechaza si su alcance queda fuera de ella, y la evaluación ignora la asignación de un rol de otra empresa. Los roles semilla son plantillas de la plataforma sin empresa (`es_semilla = 1 y empresa_id IS NULL`, exigido por la base): no se editan ni se asignan, se copian. Un administrador de empresa es un usuario activo con alcance de toda la empresa en un rol de esa empresa que concede `core.usuario.administrar` y `core.rol.administrar`; quitar al último se rechaza (`GuardiaDeAdministradores`, con bloqueo de la fila de la empresa).
- **Aislamiento (BR-CORE-001 y 002).** La empresa y la organización salen de la sesión; un recurso ajeno responde 404, igual que uno inexistente. `Pruebas/Integracion/Base/PlantillaDeAislamiento.cs` es la plantilla reutilizable: cada módulo la usa con sus rutas.
- Las pruebas de arquitectura vigilan que un módulo use de otro solo su `Contratos`, que solo dependa de lo que permite el grafo de `arquitectura-modular.md` §3 (tabla en `Pruebas/Arquitectura/Reglas/TablaDeModulos.cs`), que dominio y aplicación no usen infraestructura ni API, y que CORE no mencione el giro.
- La versión de MySQL (8.4) se escribe solo en `Compartido/Configuracion/VersionMySql.cs`; una prueba de arquitectura vigila que nadie más la escriba con números.
- Las migraciones son guiones numerados en `database/migrations/{modulo}` (ver `database/LEEME.md`).
- **El ejecutor migra todos los módulos del producto**, no solo los cargados (ADR-014 D4). El anfitrión tiene dos listas en `ModulosDeSucursal`: `DelProducto` (se migran siempre) y `Todos` (los cargados, que registran servicios y rutas). Un módulo nuevo se agrega a las dos. El ejecutor usa la misma cadena normalizada que los contextos.
- **Sesión y terminal (IT-005).** `POST /api/v1/core/sesiones` (usuario, contraseña y encabezado `X-Dispositivo`) y `POST /api/v1/core/sesiones/renovar` llevan `.SinSesion()`; `DELETE /api/v1/core/sesiones`, `GET /api/v1/core/sesiones/permisos` y `POST /api/v1/core/sesiones/contrasena` pasan por el canal con `.ConSesion(...)`. Los tokens son opacos (32 bytes aleatorios en Base64 para URL); en `core_sesion` solo se guarda su resumen SHA-256. Las contraseñas se derivan con PBKDF2-HMAC-SHA256, sal de 16 bytes y las iteraciones guardadas en el propio texto. Todo rechazo de credenciales responde lo mismo (401); un dispositivo ausente o desconocido, 403. `IVerificadorDispositivo` (en `Core.Contratos`) es el puerto que SYN implementará; mientras tanto, `DispositivoDeDesarrollo` acepta el token de la configuración y solo se registra en `Development` y `Pruebas`. **Desde IT-018 (SYN-001a) esto ya no es así: en producción las PC reales las identifica SYN y el servidor arranca sin ninguna PC registrada (ver «Terminales autorizadas (SYN)»).** El token de renovación se rota en cada renovación y solo se recuerda **una rotación hacia atrás**: reutilizar ese anterior cierra la sesión; uno más viejo recibe 401 sin cerrarla. Una sucursal suspendida no abre sesiones nuevas y sus sesiones abiertas dejan de validarse; cambiar la propia contraseña cierra las demás sesiones del usuario. `IContextoOperacion` (en `Core.Contratos`) lo llena `ValidarSesion`, que invoca el canal.
- **Una conexión y una transacción por operación (ADR-014 D2).** `IConexionOperacion` (en `Compartido/Datos`, sin dependencia del ORM) da la conexión de la operación, creada con la cadena normalizada, y `EjecutarAsync` que abre la transacción, la confirma si el resultado es correcto y la revierte si es un fallo o una excepción. Cada módulo monta su contexto sobre esa conexión con `UsarLaOperacion(...)` (en `Core.Infraestructura/Datos`): el contexto no abre su propia transacción, ejecuta sus comandos dentro de la de la operación y no puede guardar fuera de ella. Dos contextos de dos módulos en la misma operación confirman juntos o no dejan nada. La cadena se normaliza (`GuidFormat=Binary16`) en un solo lugar para los contextos: `AgregarConexionDeOperacion`; ningún módulo lee la cadena.
- **Un contexto por módulo y una prueba de modelo contra esquema** (`Pruebas/Integracion/Datos/ComparadorModeloEsquema.cs`): compara tablas, columnas, tipos, nulabilidad, llaves, índices y restricciones del modelo con lo que dejan los guiones. Un módulo nuevo agrega su prueba con su prefijo.
- Las tablas de CORE llegan con el código que las usa. Hoy: `core_organizacion`, `core_empresa` y `core_sucursal` (`core/0001`) y `core_usuario`, `core_rol`, `core_asignacion_rol` y `core_sesion` (`core/0002`, que además da a `creado_por` y `actualizado_por` de las tres primeras su llave foránea a `core_usuario`). `core/0003` agrega `core_permiso` y `core_rol_permiso`, deja `core_rol.empresa_id` opcional para los roles semilla y trae los tres permisos de CORE y el rol semilla «Administrador de empresa». Los casos de uso y las consultas están en `Core.Aplicacion` y tienen rutas de administración en `Core.Api` (`RutasDeEmpresasYSucursales`, `RutasDeUsuarios`, `RutasDeRoles`, `RutasDeSesion`), todas con su permiso: `core.sucursal.administrar`, `core.usuario.administrar` y `core.rol.administrar`. Otros módulos consultan una sucursal por `ISucursales` e impiden su suspensión implementando `IImpedimentoSuspension`.
- Para pruebas de integración de un módulo nuevo: herede de `PruebaDeIntegracion` (`Pruebas/Integracion/Base`). `FabricaAnfitrion` admite módulos de prueba (`new FabricaAnfitrion(modulo)`), módulos del producto sin cargar (`ConModulosDelProducto`) y servicios de prueba (`ConServicios`). Para probar casos de uso de CORE con los guiones reales, use `EscenarioCore` (`Pruebas/Integracion/Core`).
<!-- IT-887 mutación: no fusionar -->
