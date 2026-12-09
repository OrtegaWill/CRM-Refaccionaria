# Análisis del código: autorización de dispositivos (PC) — 9-dic-2026

Documento de solo lectura. Describe lo que el código hace HOY, verificado leyendo los archivos citados en la rama `main`
(commit de partida `d32c6da6`). No se ejecutó ningún servicio ni prueba: todo lo dicho viene de leer el código, y lo que no
pude verificar está marcado como «no verificado».

Abreviaturas de rutas (todas bajo `refaccionarias-platform/`):
- `B/` = `src/backend/`; `SYN/` = `src/backend/Modulos/Sincronizacion/`; `CORE/` = `src/backend/Modulos/Core/`.
- `F/` = `src/frontend/`; `FN/` = `src/frontend/bibliotecas/nucleo/`; `FA/` = `src/frontend/aplicacion/src/app/`.
- `M/` = `database/migrations/`.

Documento previo contrastado: `docs/propuestas/autorizacion-de-dispositivos-como-funciona-hoy-2026-12-08.md` (sección 9 de este
archivo lista las diferencias).

---

## 1. Resumen en 10 líneas

1. Una PC es una fila de `syn_dispositivo`; su identidad real es un par de claves ECDSA P-256 que genera el navegador. El servidor guarda solo la clave pública (JWK).
2. El administrador da de alta la PC (estado `pendiente`) y genera un código de 8 dígitos (15 minutos, un solo uso, solo se guarda su SHA-256). La primera PC de una sucursal se da de alta con el comando `codigo-primera-pc`.
3. La activación (`POST /api/v1/syn/activacion`, sin sesión) recibe código + clave pública + descripción (nombre opcional, navegador, sistema) y pasa la PC a `activa`.
4. Iniciar o renovar sesión exige prueba de posesión: desafío de 32 bytes (60 s, un uso) firmado con la clave privada; se verifica ANTES de revisar usuario y contraseña.
5. En cada petición con sesión, el canal lee `X-Dispositivo`, consulta la base (sin caché) y exige PC `activa`, igual a la de la sesión, y que su tipo admita el módulo de la ruta; después evalúa permiso.
6. Suspender, revocar y reactivar surten efecto en la petición siguiente; revocar es definitivo y una PC suspendida puede reactivarse.
7. Hay límites de intentos: 5 activaciones fallidas por origen (IP) o por código en 15 minutos produce 15 minutos de espera; también hay límite de desafíos sin contestar por origen.
8. Datos del equipo que sí se guardan: `navegador` y `sistema` (derivados del User-Agent en el navegador), `nombre_declarado` (texto libre) y, temporalmente, la IP como «origen» de intentos y desafíos. No se guarda huella de hardware, MAC ni User-Agent completo.
9. La identidad vive en IndexedDB de un navegador, perfil y origen concretos: cambiar cualquiera de ellos exige otra PC (otro alta + otro código).
10. Hallazgos nuevos frente al documento previo: la IP sí se almacena (temporal); `nombre_declarado` se guarda pero nunca se lee ni se muestra; el rechazo de posesión no deja `dispositivo_id` en el historial de accesos; el canal valida además el tipo de PC contra el módulo.

---

## 2. Mapa de archivos (ruta y línea)

### Backend: dominio y datos (SYN)
| Archivo | Líneas clave |
|---|---|
| `SYN/Sincronizacion.Dominio/Dispositivo.cs` | enum de estados 6-12; entidad 22-179; `Registrar` 55-76; `Activar` 79-96; `Suspender` 98-99; `Reactivar` 101-102; `Revocar` 105-115; `Transicionar` 138-148; `Recortar` 169-178 |
| `SYN/Sincronizacion.Dominio/CodigoActivacion.cs` | 8 dígitos y vigencia 12-13; `GenerarTexto` 28-29; `Resumir` 34; `Vigente` 43; `Usar` 45-49; `Anular` 52-56 |
| `SYN/Sincronizacion.Dominio/Desafio.cs` | 32 bytes y 60 s 12-13; `Origen` 32; `TieneForma` 39-40; `Crear` 42-43 |
| `SYN/Sincronizacion.Dominio/ClavePublica.cs` | validación P-256 30-64; `Leer` 67-84; `VerificarFirma` 90-109 |
| `SYN/Sincronizacion.Dominio/TipoDeDispositivo.cs` | `IntentoDeActivacion` 43-60 |
| `SYN/Sincronizacion.Dominio/EntidadDeSincronizacion.cs` | columnas de origen/cambio y `Version` 10-41; `OrigenDelCambio` 44-47 |
| `M/syn/0001_dispositivos_activacion_y_desafios.sql` | `syn_dispositivo` 59-96; `syn_codigo_activacion` 100-121; `syn_intento_activacion` 125-132; `syn_desafio` 135-147; tipos y módulos 11-54 |
| `M/syn/0003_nombre_de_pc_unico_entre_no_revocadas.sql` | columna generada `nombre_vigente` 8-15 |
| `M/syn/0009_limites_por_origen_y_por_codigo.sql` | `syn_desafio.origen` 4-7; `syn_intento_activacion.resumen_codigo` 9-12 |
| `SYN/Sincronizacion.Infraestructura/Repositorios/Repositorios.cs` | dispositivos 31-104; actividad 95-103; códigos 106-126; desafíos 128-164 (consumir 145-152, tope de vivos 130-143); candado 166-218; intentos 220-247 |
| `SYN/Sincronizacion.Infraestructura/Mapeo/Mapeos.cs` | mapeo de `syn_dispositivo` 115-132; columnas comunes 91-113 |
| `SYN/Sincronizacion.Infraestructura/Datos/ReglasDeBitacoraDeSincronizacion.cs` | bitácora de PC 10-38 |

### Backend: casos de uso y rutas
| Archivo | Líneas clave |
|---|---|
| `SYN/Sincronizacion.Aplicacion/CasosDeUsoDeActivacion.cs` | reglas numéricas 10-29; espera por intentos 35-47; `ActivarDispositivo` 58-166; `EmitirDesafio` 174-222; `VerificadorDePosesion` 229-257; `IdentificarDispositivo` 260-278; `ActividadDeDispositivos` 281-285; `ConsultaDeDispositivos` 288-315; `GenerarCodigoDeLaPrimeraPc` 335-425 |
| `SYN/Sincronizacion.Aplicacion/CasosDeUsoDeDispositivos.cs` | `RegistrarDispositivo` 12-52; `ConsultasDeDispositivos` 55-85; `GenerarCodigo` 91-115; `GeneradorDeCodigos` 117-149; `CambiarEstadoDePc` 155-206; suspender 208, reactivar 218, revocar 228 |
| `SYN/Sincronizacion.Aplicacion/Respuestas.cs` | `DispositivoDto` 8-29 (lo que ve la pantalla de PCs) |
| `SYN/Sincronizacion.Api/RutasDeActivacion.cs` | mapeo 28-34; `ActivarAsync` 36-58; `DesafiarAsync` 60-83; origen = IP 85 |
| `SYN/Sincronizacion.Api/RutasDeDispositivos.cs` | permiso 23; mapeo 25-39; `CambiarAsync` 83-100 |
| `SYN/Sincronizacion.Infraestructura/VerificadorDeDispositivo.cs` | `X-Dispositivo` no basta para abrir sesión 12-23 |
| `SYN/Sincronizacion.Contratos/DeclaracionSincronizacion.cs` | permiso y rol semilla 8, 33-37 |
| `CORE/Core.Contratos/Dispositivos.cs` | estados 4-20; motivos 23-44; puertos 54-133 |
| `CORE/Core.Api/RutasDeSesion.cs` | rutas 59-69; `IniciarAsync` 71-95; `RenovarAsync` 97-112; lectura de `X-Dispositivo` 200-201 |
| `CORE/Core.Aplicacion/CasosDeUsoDeSesion.cs` | `VerificacionDeDispositivo` 18-63; `IniciarSesion` 71-205; `ValidarSesion` 213-255; `RenovarSesion` 262-381 |
| `CORE/Core.Aplicacion/OpcionesDeSesion.cs` | vida del acceso 22, de la renovación 28, tope de rechazos 52-55 |
| `CORE/Core.Infraestructura/DispositivoDeDesarrollo.cs` | terminal de desarrollo con token fijo 28-80 |
| `B/Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs` | pasos del canal 71-135; `VerificarDispositivoAsync` 146-168; admisión de módulos 177-186 |
| `B/Anfitrion.Sucursal/Arranque/VerificadorDeDispositivoAlArrancar.cs` | rechazo del verificador de desarrollo en producción 23-47 |
| `B/Anfitrion.Sucursal/AnfitrionSucursal.cs` | terminal de desarrollo solo en Development/Pruebas 55-60 |
| `B/Anfitrion.Sucursal/Comandos/ComandosDelServidor.cs` | `codigo-primera-pc` 18, 35, 306-346, uso 403 |
| `B/Anfitrion.Sucursal/Correlacion/RegistroDeAccesoMiddleware.cs` | registro de acceso 10-43 |
| `B/Compartido/Datos/InterceptorDeBitacora.cs`, `EscritorDeBitacora.cs` | bitácora automática 95-166; inserción 22-62 |

### Frontend
| Archivo | Líneas clave |
|---|---|
| `FN/dispositivo/dispositivo.servicio.ts` | mensajes 15-22; `describirEquipo` 81-101; `cargar` 149-164; `activar` 180-225; `probarPosesion` 228-246; `olvidar` 249-259; errores 262-277 |
| `FN/dispositivo/almacen-identidad.ts` | base/tienda/clave 318-320; `AlmacenIndexedDb` 334-377 |
| `FN/dispositivo/claves.ts` | `generarPar` 35-37; `exportarPublica` 40-43; `firmarDesafio` 46-53 |
| `FN/dispositivo/dispositivos.servicio.ts` y `dispositivos.tipos.ts` | cliente de administración (rutas `/syn/dispositivos…`) |
| `FN/dispositivo/syn.mensajes.ts` | textos de errores de SYN 2-17 |
| `FN/sesion/sesion.interceptor.ts` | cabeceras 67-81; manejo de 403 120-128 |
| `FN/sesion/sesion.servicio.ts` | rutas sin sesión 95-98; `iniciar` 197-246; renovación 483-523 |
| `FA/activar-pc/activar-pc.ts` / `.html` | pantalla de activación 33-47 / 50-83 |
| `FA/terminal-no-autorizada/terminal-no-autorizada.ts` | «Activar de nuevo» 49-58 |
| `FA/administracion/pcs/pcs.ts` | pantalla Administración → PCs 54-78, 176-179, 245-286 |
| `FA/app.config.ts` 59; `FA/app.ts` 40-42; `FA/entorno.ts` 16; `FA/entorno.desarrollo.ts` 17; `FA/app.routes.ts` 74 | carga de identidad, bandera `pcConParDeClaves` y ruta protegida |

---

## 3. Qué datos se guardan del dispositivo

### 3.1 Tabla `syn_dispositivo` (migración `M/syn/0001…sql:59-96`, `0003`)

| Columna | Tipo | Valor / reglas | Quién y cuándo la escribe |
|---|---|---|---|
| `id` | BINARY(16) | UUID v7; es el valor de `X-Dispositivo` | Servidor, al registrar (`Dispositivo.cs:55-76`, `CasosDeUsoDeDispositivos.cs:21-22`) |
| `empresa_id`, `sucursal_id` | BINARY(16) | Salen de la sesión del administrador, nunca del cliente | `RegistrarDispositivo` (`CasosDeUsoDeDispositivos.cs:21-22`); en el comando, de la sucursal activa (`CasosDeUsoDeActivacion.cs:387`) |
| `nombre` | VARCHAR(100) | Obligatorio, sin caracteres de control; único entre no revocadas de la sucursal | Administrador, al registrar (`Dispositivo.cs:59, 150-167`; unicidad `0003:8-15`) |
| `tipo` | VARCHAR(20) | `caja`, `mostrador`, `almacen`, `administracion`, `taller` (FK a `syn_tipo_dispositivo`) | Administrador, al registrar. No hay forma de cambiarlo después |
| `estado` | VARCHAR(20) | `pendiente`, `activa`, `suspendida`, `revocada` (CHECK) | Servidor: `pendiente` al alta; luego por las transiciones (§6) |
| `clave_publica` | VARCHAR(400) | JWK canónico `{"crv","kty","x","y"}`; nulo hasta activar | `Dispositivo.Activar` (`Dispositivo.cs:88`) con lo que envía el navegador |
| `nombre_declarado` | VARCHAR(100) | Texto libre opcional que escribe la persona en la pantalla de activación; recortado a 100, sin caracteres de control | `Dispositivo.Activar` (`Dispositivo.cs:89`) |
| `navegador` | VARCHAR(100) | Ej. «Chrome 131», «Edge 131», derivado del User-Agent en el navegador | `Dispositivo.Activar` (`Dispositivo.cs:90`) |
| `sistema` | VARCHAR(100) | Ej. «Windows», «Linux», derivado del User-Agent | `Dispositivo.Activar` (`Dispositivo.cs:91`) |
| `activada_en` | DATETIME(3) UTC | Momento de la activación | `Dispositivo.Activar` (`Dispositivo.cs:93`) |
| `ultima_actividad_en` | DATETIME(3) UTC | Última petición de la PC con sesión válida; a lo más cada 5 minutos | `ActividadDeDispositivos` → `UPDATE` directo, solo si `estado='activa'` y han pasado ≥5 min (`Repositorios.cs:95-103`); lo dispara el canal (`CanalDePeticionesMiddleware.cs:100-103`). No cambia `version` |
| `creado_en`, `creado_por` | DATETIME / BINARY(16) | Fecha de alta y usuario que dio de alta (nulo si fue el comando) | `MarcarCreada` (`EntidadDeSincronizacion.cs:24-32`) |
| `dispositivo_id` | BINARY(16) | PC desde la que se dio de alta (nulo si fue el comando; sin FK) | `MarcarCreada`; no se actualiza en cambios (`MarcarCambiada` 34-40 no lo toca) |
| `actualizado_en`, `actualizado_por` | DATETIME / BINARY(16) | Último cambio de estado y quién (nulo en la activación porque `OrigenDelCambio(null, pc.Id)`, `CasosDeUsoDeActivacion.cs:146`) | `MarcarCambiada` |
| `version` | INT | Concurrencia optimista; sube en cada cambio | `MarcarCambiada` |
| `nombre_vigente` | VARCHAR(100) generada | `nombre` si no está revocada, NULL si lo está (libera el nombre) | Base de datos (`0003:8-12`) |

Tablas relacionadas:
- `syn_codigo_activacion` (`0001:100-121`): `pc_id`, `resumen` BINARY(32) UNIQUE (SHA-256 del código), `vence_en`, `usado_en`, columnas de origen/cambio. Nunca se borra (no hay purga en el código leído).
- `syn_desafio` (`0001:135-147`, `0009:4-7`): `pc_id`, `resumen` BINARY(32) UNIQUE, `creado_en`, `vence_en`, `consumido_en`, `origen` VARCHAR(64) (IP; queda NULL cuando se contesta con firma válida).
- `syn_intento_activacion` (`0001:125-132`, `0009:9-12`): `origen` (IP), `ocurrido_en`, `resumen_codigo` (SHA-256 del código intentado, o NULL).

### 3.2 Qué envía el navegador en cada llamada

| Llamada | Cuerpo | Cabeceras que agrega la aplicación |
|---|---|---|
| `POST /api/v1/syn/activacion` (`dispositivo.servicio.ts:202-208`) | `{ codigo, clavePublica: {kty, crv, x, y}, descripcion: {nombre?, navegador, sistema} }` | `X-Correlacion`; no hay `X-Dispositivo` porque aún no hay identidad; sin `Authorization` (`sesion.servicio.ts:95-98`, `sesion.interceptor.ts:67-81`) |
| `POST /api/v1/syn/desafios` (`dispositivo.servicio.ts:234-236`) | `{ dispositivoId }` | `X-Correlacion`, `X-Dispositivo`; sin `Authorization` |
| `POST /api/v1/core/sesiones` (`sesion.servicio.ts:215-221`) | `{ nombreAcceso, contrasena, dispositivo: { id, desafio, firma } }` | `X-Correlacion`, `X-Dispositivo`; sin `Authorization` |
| `POST /api/v1/core/sesiones/renovar` (`sesion.servicio.ts:497-505`) | `{ tokenRenovacion, dispositivo: { id, desafio, firma } }` | igual que la anterior |
| Cualquier otra petición | la propia de la operación | `X-Correlacion`, `X-Dispositivo`, `Authorization: Bearer …` (`sesion.interceptor.ts:67-80`) |

El navegador, además, envía por sí solo `User-Agent`, `Origin`, `Host`, etc.; la aplicación no los añade y el servidor, por lo que se
leyó, no los usa (ver 3.3). Con la bandera `pcConParDeClaves` apagada (solo `entorno.desarrollo.ts:17`) se usaría `tokenTerminal` en
`X-Dispositivo` (`sesion.interceptor.ts:73`); en producción la bandera es `true` (`FA/entorno.ts:16`).

### 3.3 ¿Se guarda IP, User-Agent, nombre de equipo, huella u otro dato del equipo?

| Dato | ¿Se guarda? | Evidencia |
|---|---|---|
| **IP / dirección de red** | **SÍ, temporal y solo como «origen» para límites** | Se toma de `http.Connection.RemoteIpAddress` (`RutasDeActivacion.cs:85`) y se guarda en `syn_intento_activacion.origen` (solo intentos de activación FALLIDOS; `CasosDeUsoDeActivacion.cs:116`, `Dominio/TipoDeDispositivo.cs:58-59`) y en `syn_desafio.origen` (`Desafio.cs:31-43`). Se borra el origen del desafío al contestarlo con firma válida (`Repositorios.cs:154-156`). Los intentos se purgan a los 30 minutos al llegar otra activación (`CasosDeUsoDeActivacion.cs:28, 89`; `Repositorios.cs:242-246`); los desafíos vencidos hace más de 1 día se borran al emitir otro (`Repositorios.cs:135-137`). No se guarda en `syn_dispositivo`, `core_sesion` ni `core_bitacora`. No hay `ForwardedHeaders` en el backend (búsqueda sin resultados), así que tras un proxy inverso sería la IP del proxy (despliegue real no verificado) |
| **User-Agent completo** | **NO** | El único uso del User-Agent está en el navegador: `describirEquipo` lo reduce a «navegador + versión mayor» y «sistema» (`dispositivo.servicio.ts:81-101`). El backend no lee la cabecera `User-Agent` (búsqueda de `User-Agent`/`UserAgent` en `src/backend` sin resultados fuera de pruebas) |
| **Navegador y sistema (derivados del UA)** | **SÍ**, permanentes | `syn_dispositivo.navegador` y `.sistema` (`Dispositivo.cs:90-91`, `0001:68-69`); se devuelven en la API como `descripcion` (`Respuestas.cs:25`) |
| **Nombre de equipo / nombre declarado** | **SÍ, pero es texto libre, no el nombre de Windows** | `syn_dispositivo.nombre_declarado` (`Dispositivo.cs:89`). El navegador no puede leer el nombre de Windows; lo que se guarda es lo que la persona escribe en «Nombre de esta computadora (opcional)» (`activar-pc.html:73-77`). Sorprende: **ningún código lee `NombreDeclarado`** (solo el mapeo `Mapeos.cs:127` y la asignación `Dispositivo.cs:89`); no sale en la API (`Respuestas.cs`) ni en la pantalla |
| **Huella (fingerprint) o datos de hardware, MAC, número de serie** | **NO** | No existe código que los recoja ni columnas para ellos (revisión de `syn_dispositivo`, `describirEquipo` y los cuerpos de §3.2) |
| **Clave pública** | **SÍ** | `clave_publica` (§3.1). Es el único identificador criptográfico |
| **Cookies / localStorage** | **NO** como identidad | La identidad está en IndexedDB (`almacen-identidad.ts:318-320`); los tokens de sesión solo en memoria (comentario `sesion.servicio.ts:106-110`) |

Bitácora, sesiones, eventos y registros:
- **Bitácora (`core_bitacora`)**: columnas `empresa_id`, `sucursal_id`, `usuario_id`, `dispositivo_id`, `entidad`, `entidad_id`, `accion`, `valores_anteriores/nuevos` (JSON), `correlacion` (`M/core/0005…sql:11-31`). Para `syn_dispositivo` se registra entidad `pc` con acciones `alta`, `activar`, `suspender`, `reactivar`, `revocar` (`ReglasDeBitacoraDeSincronizacion.cs:14-36`); se excluyen `ClavePublica` y `UltimaActividadEn` (línea 16). Por lo tanto `valores_nuevos` de un `alta` y de un `activar` sí incluyen `navegador`, `sistema`, `nombreDeclarado`, `activadaEn` y `estado` (lógica en `InterceptorDeBitacora.cs:95-131`). Nunca incluyen IP. El actor de la acción `activar` queda sin usuario (por `ActualizadoPor=null`, `CasosDeUsoDeActivacion.cs:146`; el valor final de `usuario_id`/`dispositivo_id` depende de `operacion.Auditoria`, que no verifiqué para rutas sin sesión; además el interceptor busca la propiedad `DispositivoId` y la entidad usa `DispositivoOrigenId`, `InterceptorDeBitacora.cs:141,169-170`, por lo que probablemente cae al contexto de auditoría: no verificado).
- **Sesiones (`core_sesion`)**: `usuario_id`, `sucursal_id`, `estado`, `motivo`, resúmenes de tokens, vencimientos, `dispositivo_id`, `creado_*` (`M/core/0002…sql:98-143`). **No hay IP ni User-Agent**. `dispositivo_id` queda NULL en rechazos por posesión/dispositivo (ver `CasosDeUsoDeSesion.cs:98`: `RegistrarRechazoAsync(motivo, null, null, null, …)`), aunque la PC sea conocida.
- **Eventos**: los casos de uso de dispositivos y activación no publican eventos (sin referencias a `IEventos`/`Publicar` en `CasosDeUsoDeDispositivos.cs` ni `CasosDeUsoDeActivacion.cs`); la bandeja de salida de SYN es para sincronización con el central y no se alimenta aquí.
- **Registros (logs)**: `RegistroDeAccesoMiddleware` escribe solo método, ruta sin consulta, estado y duración (`RegistroDeAccesoMiddleware.cs:36-41`); «Nunca incluye cadena de consulta, encabezados ni cuerpos» (comentario líneas 5-6). El comando `codigo-primera-pc` registra id, nombre, tipo y sucursal de la PC, nunca el código (`ComandosDelServidor.cs:340-341`). No hay otros `Log*` en SYN ni en las rutas de sesión (búsqueda sin resultados).

---

## 4. Flujo paso a paso

### 4.1 Alta por el administrador (pantalla Administración → PCs)
1. La ruta `/administracion/pcs` exige el permiso `syn.dispositivo.administrar` y la bandera `pcConParDeClaves` (`app.routes.ts:74`; `administracion.ts:43`). La pantalla lista con filtros por estado y tipo (`pcs.ts:122-135, 181-202`) y registra con el diálogo `PcNueva` (`pcs.ts:236-243`; atajo Alt+N).
2. `POST /api/v1/syn/dispositivos` con `{nombre, tipo}` (`RutasDeDispositivos.cs:26-30`, `RegistrarAsync`). El caso de uso `RegistrarDispositivo` (`CasosDeUsoDeDispositivos.cs:15-51`): valida nombre/tipo (`Dispositivo.cs:59-64`), comprueba que el tipo exista (línea 29), que el nombre no esté en uso entre no revocadas de la sucursal (34-37) y guarda en estado `pendiente` con empresa y sucursal de la sesión (21-22). Una carrera por el mismo nombre la resuelve la base (índice único; `ConflictoDeUnicidadException`, 43-46).
3. Se registra en bitácora `pc/alta` (§3.3).

### 4.2 Código de activación
1. Botón «Generar código» → `POST /api/v1/syn/dispositivos/{id}/codigo` (`pcs.ts:245-261`; `RutasDeDispositivos.cs:31`).
2. `GenerarCodigo` busca la PC en la empresa y sucursal de la sesión (404 si no) y llama `GeneradorDeCodigos.GenerarAsync` (`CasosDeUsoDeDispositivos.cs:98-114`): solo si la PC está `pendiente` (125-129); anula los códigos vigentes anteriores de esa PC poniendo `vence_en = ahora` (131-134); genera 8 dígitos con `RandomNumberGenerator.GetInt32(0, 100_000_000)` (`CodigoActivacion.cs:28-29`), reintenta hasta 10 veces si el resumen ya existe (136-143), guarda solo el SHA-256 (`CodigoActivacion.cs:36-41`) y devuelve el código en claro una sola vez con `Cache-Control: no-store` (`RutasDeDispositivos.cs:73-81`).
3. La interfaz lo muestra en un diálogo de un solo uso (`pcs.ts:255-260`).
4. Comando del servidor `codigo-primera-pc --nombre --tipo [--sucursal] [--confirmar]` (`ComandosDelServidor.cs:18, 306-346`; lógica `CasosDeUsoDeActivacion.cs:335-425`): sin sesión ni red, usa solo la base. Elige la única sucursal activa (o exige `--sucursal`, 348-362); si el nombre ya existe como PC pendiente del mismo tipo, emite un código nuevo y anula el anterior (365-385); si existe en otro estado, falla (`PcYaActivada`, 369-372); si la sucursal ya tiene una PC activa pide `--confirmar` (404-407, código de salida 3); imprime el código en la consola, nunca al log (340-344).

### 4.3 Activación (en la PC)
1. Al arrancar, `provideAppInitializer(() => inject(DispositivoServicio).cargar())` (`app.config.ts:59`) lee IndexedDB (`dispositivo.servicio.ts:149-164`). Sin identidad, `requiereActivacion` es verdadero y la aplicación muestra «Activar esta computadora» en lugar del inicio de sesión (`app.ts:40-42`).
2. La pantalla pide código (8 dígitos) y nombre opcional (`activar-pc.html:60-77`; validación `/^\d{8}$/` en `activar-pc.ts:37-39`). Si el contexto no es seguro (ni HTTPS ni localhost, o no hay WebCrypto) no intenta activar (`dispositivo.servicio.ts:139-141, 181-183`); si no hay IndexedDB, tampoco (184-186).
3. `activar` genera el par ECDSA P-256 con la privada **no extraíble** (`claves.ts:35-37`), exporta la pública (`claves.ts:40-43`), arma la descripción (nombre, navegador, sistema) y hace `POST /syn/activacion` (`dispositivo.servicio.ts:187-208`).
4. Servidor (`RutasDeActivacion.cs:36-58`; `CasosDeUsoDeActivacion.cs:58-166`): valida la clave (P-256, punto en la curva; una clave mal formada da 400 y no cuenta como intento, 71-76); toma dos candados por MySQL `GET_LOCK` (por origen y por código) para serializar el conteo (84-95; `Repositorios.cs:166-218`); revisa la espera por intentos (101-108); busca el código por resumen con `FOR UPDATE` (128; `Repositorios.cs:117-120`) y exige: código vigente (no usado y no vencido), PC aún `pendiente` y sucursal que acepta operaciones (129-144). Si todo es correcto, `Activar` guarda clave y descripción y pone `activa` (`Dispositivo.cs:79-96`), marca el código usado (153) y guarda ambos (154-157); si hay conflicto de versión, rechaza (159-162). Responde 201 con `{dispositivoId, sucursal{id,codigo,nombre}, tipo}` (164; `RutasDeActivacion.cs:56-57`).
5. Cualquier otro caso (código inexistente, vencido, usado, PC no pendiente, espera por intentos, sucursal sin operaciones, forma inválida) devuelve el mismo 422 `syn.activacion.no_valida` y guarda un intento fallido (`CasosDeUsoDeActivacion.cs:116-117`; `RutasDeActivacion.cs:57-58`).
6. El navegador guarda `{dispositivoId, par, sucursal, tipo}` en IndexedDB solo si el servidor aceptó (`dispositivo.servicio.ts:212-224`; `almacen-identidad.ts:370-372`); si no pudo guardar, avisa que hay que pedir otro código (221-222).

### 4.4 Inicio de sesión con desafío y firma
1. Con la bandera activa, `SesionServicio.iniciar` llama primero `probarPosesion` (`sesion.servicio.ts:197-201`), que hace `POST /syn/desafios {dispositivoId}` (`dispositivo.servicio.ts:234-236`).
2. `EmitirDesafio` (`CasosDeUsoDeActivacion.cs:174-222`): toma un candado por origen (183-188); PC desconocida → 403 sin motivo; PC no `activa` → 403 con `motivo` (`suspendida`, `revocada` o `no-reconocida` para `pendiente`) (192-201, 216-221); si el origen ya llegó al límite de desafíos sin contestar → 429 (204-208; `RutasDeActivacion.cs:75-78`); si no, genera 32 bytes aleatorios en base64url (43 caracteres), guarda su SHA-256 con el origen y devuelve `{desafio, venceEn}` (210-213). Conserva como máximo 20 desafíos vivos por PC, descartando los más viejos (`Repositorios.cs:130-143`).
3. El navegador firma los bytes UTF-8 del texto del desafío con ECDSA P-256/SHA-256 y entrega la firma P1363 (r‖s, 64 bytes) en base64url (`claves.ts:46-53`).
4. `POST /core/sesiones` con `{nombreAcceso, contrasena, dispositivo:{id, desafio, firma}}` (`sesion.servicio.ts:215-221`). `IniciarSesion` (`CasosDeUsoDeSesion.cs:90-182`) verifica la terminal **antes** de mirar usuario y contraseña (95): con prueba, usa `VerificadorDePosesion` (`CasosDeUsoDeSesion.cs:32-44`), que (`CasosDeUsoDeActivacion.cs:231-256`) (a) busca la PC por `prueba.Id`, (b) exige `activa`, (c) lee la clave pública guardada, (d) exige que el desafío tenga forma de 43 caracteres base64url, (e) **consume** el desafío con un `UPDATE … WHERE consumido_en IS NULL AND vence_en > ahora` (`Repositorios.cs:145-152`; debe afectar exactamente una fila) y solo después (f) verifica la firma (`ClavePublica.cs:90-109`), y (g) marca el desafío como contestado quitándole el origen (`Repositorios.cs:154-156`). El `X-Dispositivo` del inicio de sesión **no se usa** cuando hay prueba (`CasosDeUsoDeSesion.cs:32-44`).
5. Cualquier falla de la terminal → `403 core.sesion.dispositivo_no_autorizado` con `motivo` solo si la PC es conocida (`RutasDeSesion.cs:92`; `VerificadorDePosesion` devuelve `no-reconocida` si falla desafío o firma, línea 250) y se anota un rechazo en `core_sesion` con motivo interno (`dispositivo_desconocido`, `dispositivo_no_activo`, `dispositivo_posesion_no_valida`; `Core.Contratos/Dispositivos.cs:39-44`; `CasosDeUsoDeSesion.cs:98`), con tope de 20 rechazos por minuto por terminal (`OpcionesDeSesion.cs:52-55`; `CasosDeUsoDeSesion.cs:195-204`).
6. Con la PC válida siguen: sucursal de la PC, credenciales, estado del usuario, contraseña temporal, sucursal activa y asignación de rol (`CasosDeUsoDeSesion.cs:102-160`); se crea la sesión ligada a `dispositivo_id` (167-177) con acceso de 15 minutos y renovación de 10 horas (`OpcionesDeSesion.cs:22, 28`).
7. Renovar sesión (`POST /core/sesiones/renovar`) también lleva desafío y firma: cada renovación pide un desafío nuevo (`sesion.servicio.ts:487-505`); el servidor verifica la posesión (`CasosDeUsoDeSesion.cs:304-308`), exige que la PC sea la de la sesión (si no, cierra la sesión con `otro_dispositivo`, 332-337) y mantiene el tope de 10 horas (339-344).

### 4.5 Cada petición con sesión (canal)
`CanalDePeticionesMiddleware.AutenticarYAutorizarAsync` (`CanalDePeticionesMiddleware.cs:71-135`), para toda ruta que no sea `.SinSesion()`:
1. Lee `X-Dispositivo` (77); vacío → 403 sin motivo. Pregunta a cada `IVerificadorDispositivo` registrado (154-165); el de SYN (`IdentificarDispositivo`, `CasosDeUsoDeActivacion.cs:260-278`) hace una consulta a la base por cada petición, sin caché (`Repositorios.cs:45-46`). PC desconocida → 403 sin motivo; PC no `activa` → 403 con motivo (158-161).
2. Valida el token de acceso de la sesión (84-88; 401 si no vale); el usuario debe seguir activo y la sucursal activa (`CasosDeUsoDeSesion.cs:223-254`).
3. La PC del encabezado debe ser la de la sesión y de su sucursal; si no, 403 (93-96).
4. Se anota la actividad (≤1 vez por 5 minutos) (100-103) **después** de comprobar que la sesión pertenece a esa PC.
5. Cambio de contraseña pendiente (106-109); módulo habilitado (112-119); **tipo de PC admite el módulo de la ruta** (123-126; CORE y SYN siempre admitidos, 179-182; una ruta sin módulo se niega); y permiso consultado en ese momento (129-132).
6. En el navegador, un 403 con el código `core.sesion.dispositivo_no_autorizado` llama `sesion.revocarTerminal(motivo)` (`sesion.interceptor.ts:120-122`) y la aplicación muestra «Terminal no autorizada», conservando lo capturado (`terminal-no-autorizada.ts:22-32`).

### 4.6 Suspensión, reactivación, revocación
- Rutas `POST /syn/dispositivos/{id}/suspender|reactivar|revocar` (`RutasDeDispositivos.cs:32-38`). Cuerpo opcional `{version}`: si viene y no es la versión actual, 409 `version_obsoleta` (`CasosDeUsoDeDispositivos.cs:182-185`).
- No se permite **suspender ni revocar la PC desde la que se opera** (`ProhibidaSobreLaPropia`: suspender 213, revocar 233; comprobación 177-180); reactivar sí (223).
- La interfaz ofrece las tres con confirmación; revocar exige escribir el nombre de la PC (`pcs.ts:263-286`) y no ofrece suspender/revocar sobre la propia (265).
- El efecto es en la **petición siguiente** porque el canal lee el estado en cada petición (§4.5); además el siguiente desafío o renovación recibe 403 con motivo.
- Una PC revocada no vuelve: «se activa de nuevo como otra PC» (`Dispositivo.cs:17-21`); su nombre queda libre para otra PC (`0003:8-12`).

### 4.7 Expiración
- Código de activación: 15 minutos (`CodigoActivacion.cs:13`) y un solo uso (`Usar`, 45-49); al generar otro, el anterior vence ya (`GeneradorDeCodigos` 131-134).
- Desafío: 60 segundos y un solo uso (`Desafio.cs:12-13`; `Repositorios.cs:149`).
- Sesión: acceso 15 min; renovación hasta 10 horas contadas desde el inicio (`OpcionesDeSesion.cs:22, 28`; `CasosDeUsoDeSesion.cs:258-260` comentario).
- **La PC en sí no expira**: `Dispositivo` no tiene vencimiento ni rotación de clave; `ultima_actividad_en` es solo informativa y ninguna regla desactiva una PC inactiva (búsqueda de uso de `UltimaActividadEn` solo en repositorio, DTO y bitácora excluida).

---

## 5. Criptografía y almacenamiento

| Aspecto | Valor | Evidencia |
|---|---|---|
| Algoritmo de clave | ECDSA, curva P-256 (nistP256) | `claves.ts:8-9, 35-37`; `ClavePublica.cs:32, 44` |
| Clave privada | `extractable: false`; vive como objeto `CryptoKey` en IndexedDB del navegador (base `plataforma-pc`, tienda `identidad`, clave `pc`) | `claves.ts:36`; `almacen-identidad.ts:318-320, 370-372` |
| Clave pública | JWK con `kty,crv,x,y`; el servidor valida longitud 32 bytes por coordenada, base64url y que el punto esté en la curva; guarda JSON ordenado | `ClavePublica.cs:30-64` |
| Firma | ECDSA con SHA-256 sobre los bytes UTF-8 del texto del desafío; formato IEEE P1363 (64 bytes r‖s), en base64url sin relleno | `claves.ts:46-53`; `ClavePublica.cs:90-109` |
| Desafío | 32 bytes de `RandomNumberGenerator`, base64url (43 caracteres); solo se guarda SHA-256 (BINARY(32), UNIQUE); TTL 60 s; un uso (`UPDATE` atómico con `consumido_en IS NULL`) | `Desafio.cs:12-36`; `Repositorios.cs:145-152`; `0001:135-147` |
| Código de activación | 8 dígitos de `RandomNumberGenerator.GetInt32` (10^8 posibilidades); solo SHA-256 (sin sal), UNIQUE; TTL 15 min; un uso | `CodigoActivacion.cs:12-41`; `0001:100-121` |
| Orden de consumo | El desafío se consume ANTES de verificar la firma: un desafío no admite segundo intento aunque la firma falle | `CasosDeUsoDeActivacion.cs:224-228, 245-248` |
| Límites de activación | 5 intentos fallidos por origen **o** por código en 15 minutos → 15 minutos de espera; durante la espera ni el código correcto sirve; conteo serializado con `GET_LOCK` (10 s de espera) | `CasosDeUsoDeActivacion.cs:13-28, 35-47, 84-108`; `Repositorios.cs:166-218` |
| Límite de desafíos | Cuenta como fallo el desafío que no se contestó con firma válida; con 5 en 15 minutos por origen no se emite otro durante 15 minutos (responde 429, no 403); además máximo 20 vivos por PC | `CasosDeUsoDeActivacion.cs:168-172, 204-208`; `RutasDeActivacion.cs:75-78`; `Repositorios.cs:139-142` |
| Límite del cuerpo | 4 KiB en activación y desafíos; 16 KiB en administración | `RutasDeActivacion.cs:26`; `RutasComunes.cs:34` |
| Respuestas | Activación y desafío con `Cache-Control: no-store`; el código en claro también | `RutasDeActivacion.cs:49, 72`; `RutasDeDispositivos.cs:77` |
| Reintentos | Un desafío fallido o vencido obliga a pedir otro (la aplicación pide uno nuevo por cada intento de inicio o renovación) | `dispositivo.servicio.ts:227-246` |

---

## 6. Estados y transiciones permitidas

Estados: `pendiente`, `activa`, `suspendida`, `revocada` (`Dispositivo.cs:6-12`; CHECK en `0001:90-94`).

| Desde → hacia | Acción | Permitida | Condiciones |
|---|---|---|---|
| (nueva) → `pendiente` | alta | Sí | tipo existente, nombre libre entre no revocadas (`CasosDeUsoDeDispositivos.cs:29-37`) |
| `pendiente` → `activa` | activación con código | Sí, única entrada a `activa` | código vigente + clave válida + sucursal que acepta operaciones (`CasosDeUsoDeActivacion.cs:128-157`) |
| `activa` → `suspendida` | suspender | Sí | no la PC propia (`CasosDeUsoDeDispositivos.cs:177-180, 213`) |
| `suspendida` → `activa` | reactivar | Sí | conserva la misma clave; no pide código (`Dispositivo.cs:101-102`) |
| `pendiente`/`activa`/`suspendida` → `revocada` | revocar | Sí | no la PC propia (233); definitiva |
| `revocada` → cualquiera | — | No | `Revocar` falla si ya está revocada (`Dispositivo.cs:107-110`); no hay otra transición desde `revocada` |
| `activa`/`suspendida` → `pendiente` | — | No existe | no hay acción para volver a pedir código a una PC ya activada; `GenerarCodigo` exige `pendiente` (`CasosDeUsoDeDispositivos.cs:125-129`) |

Cualquier transición no permitida devuelve `syn.dispositivo.transicion_invalida` (`Dispositivo.cs:85, 109, 142`; texto en `syn.mensajes.ts:12-13`). Una PC `pendiente` puede revocarse (comentario en `Dispositivo.cs:104`), lo que sirve para descartar un alta no usada.

---

## 7. Permisos requeridos

| Operación | Ruta | Acceso |
|---|---|---|
| Listar / obtener PCs | `GET /syn/dispositivos`, `GET /syn/dispositivos/{id}` | Sesión + PC activa + permiso `syn.dispositivo.administrar`; ve solo las PC de la empresa y sucursal de su sesión; otra sucursal o empresa responde 404 (`RutasDeDispositivos.cs:23, 28-29`; `Repositorios.cs:42-43, 55-72`) |
| Alta | `POST /syn/dispositivos` | Igual |
| Generar código | `POST /syn/dispositivos/{id}/codigo` | Igual |
| Suspender / reactivar / revocar | `POST /syn/dispositivos/{id}/…` | Igual; suspender y revocar prohibidos sobre la PC de la sesión |
| Activación | `POST /syn/activacion` | `.SinSesion()`: sin sesión ni permiso; protegido por el código y los límites (`RutasDeActivacion.cs:31`) |
| Desafío | `POST /syn/desafios` | `.SinSesion()`; solo con un `dispositivoId` (no secreto) (`RutasDeActivacion.cs:32`) |
| Estado de la conexión | `GET /syn/estado` | Cualquier sesión válida, sin permiso concreto (`RutasDeActivacion.cs:33`) |
| Iniciar / renovar sesión | `POST /core/sesiones`, `/sesiones/renovar` | `.SinSesion()`; verifican ellas mismas la PC (`RutasDeSesion.cs:61-62`) |
| Comando `codigo-primera-pc` | línea de comandos del servidor | Sin sesión ni permiso: quien lo corre ya tiene acceso al servidor y a la base (`ComandosDelServidor.cs:14-16`) |

El permiso `syn.dispositivo.administrar` exige asignación con alcance de toda la empresa y lo trae el rol semilla «Administrador de
empresa» (`DeclaracionSincronizacion.cs:33-37`). Antes del permiso, el canal exige además que la PC desde la que se administra esté
`activa`, que sea la de la sesión y que su tipo admita el módulo (CORE/SYN siempre admitidos) (`CanalDePeticionesMiddleware.cs:93-126`).

---

## 8. Casos borde y límites reales

- **Cambio de origen (`localhost` ↔ IP)**: IndexedDB es por origen; otro origen = sin identidad = pantalla de activación = otra PC (con otro alta y otro código). El backend **no filtra por `Host` ni `Origin`** (no hay `UseCors`/`AllowedHosts`/`HostFiltering` en `Anfitrion.Sucursal`, búsqueda sin resultados; archivos `appsettings` no revisados). Además, desde un origen sin contexto seguro (HTTP sin localhost) no se puede ni activar (`dispositivo.servicio.ts:139-141`; `activar-pc.html:53-58`).
- **Borrar datos del navegador / ventana privada / otro navegador / otro perfil**: se pierde la clave privada; en el servidor la PC sigue `activa` con su clave pública y quedará como PC «huérfana» (sin que nada la marque) hasta que el administrador la revoque; para trabajar hace falta una PC nueva con código nuevo. Sin IndexedDB (ventana privada en algunos navegadores) la activación se bloquea con mensaje (`dispositivo.servicio.ts:184-186`). La aplicación no pide almacenamiento persistente (búsqueda de `persist` en `almacen-identidad.ts` sin resultados): el navegador podría desalojar la identidad bajo presión de disco (no verificado en ejecución).
- **Varios navegadores en la misma computadora**: cada uno se activa como una PC distinta; el servidor no puede relacionarlas (no hay identificador de máquina). El administrador solo ve nombre, tipo, navegador y sistema (`Respuestas.cs:8-29`); el nombre declarado no se muestra (§3.3).
- **Reactivar**: solo desde `suspendida`; conserva la clave, así que la PC vuelve a operar sin código ni nueva activación (`Dispositivo.cs:101-102`). Una `revocada` no se reactiva.
- **«Activar de nuevo»** (PC revocada o no reconocida): la interfaz borra la identidad local (`olvidar`, `dispositivo.servicio.ts:249-259`) y vuelve a la pantalla de activación; hace falta un código de una PC `pendiente` (nueva). Con `suspendida` no se ofrece (`terminal-no-autorizada.ts:49-58`).
- **Código vencido, usado o equivocado**: siempre el mismo 422; cuenta un intento fallido; con 5 fallos del mismo origen o del mismo código en 15 minutos hay 15 minutos de espera durante los cuales ni el código bueno sirve (`CasosDeUsoDeActivacion.cs:101-108`). Cuando se genera un código nuevo para la misma PC, el anterior deja de servir (`GeneradorDeCodigos` 131-134).
- **Concurrencia**: dos activaciones con el mismo código a la vez: candado por código y `FOR UPDATE` sobre código y PC; el segundo ve el código usado o la PC ya no pendiente y recibe 422 (`CasosDeUsoDeActivacion.cs:84-95, 128-137`). Dos altas con el mismo nombre: gana una por el índice único (`CasosDeUsoDeDispositivos.cs:43-46`). Dos cambios de estado a la vez: gana uno; el otro recibe `version_obsoleta` (`CasosDeUsoDeDispositivos.cs:193-200`). Si no se logra tomar el candado en 10 s, se devuelve el rechazo uniforme (`Repositorios.cs:185-188`).
- **PC no en la sucursal de la sesión**: una PC cuyo `sucursal_id` no coincida con el de la sesión es rechazada con 403 por el canal (`CanalDePeticionesMiddleware.cs:93-96`).
- **Sin `X-Dispositivo`** en una ruta con sesión: 403 (`CanalDePeticionesMiddleware.cs:149-152`).
- **Terminal de desarrollo** (token fijo en `X-Dispositivo`): solo se registra en `Development` y `Pruebas` (`AnfitrionSucursal.cs:55-60`) y el arranque en producción se detiene si encuentra un verificador de desarrollo (`VerificadorDeDispositivoAlArrancar.cs:30-44`).
- **Sin identidad pero con desafío**: un `dispositivoId` no GUID o inexistente da el mismo 403 sin motivo (`RutasDeActivacion.cs:65-67`).

---

## 9. Diferencias entre el documento previo y el código

| # | Documento previo (8-dic) | Lo que dice el código |
|---|---|---|
| 1 | «No se usa MAC, IP, nombre de Windows ni cookies como identidad» (§6) y no menciona qué datos del equipo se guardan | Cierto como identidad, pero **omite** que se guardan `navegador`, `sistema` y `nombre_declarado` en `syn_dispositivo` (`Dispositivo.cs:89-91`) y que **la IP se guarda** temporalmente en `syn_desafio.origen` y `syn_intento_activacion.origen` para los límites (`RutasDeActivacion.cs:85`; `CasosDeUsoDeActivacion.cs:116`) |
| 2 | §2 «Clave pública y estado de la PC: JWK, sucursal, tipo, estado, última actividad» | Falta nombre, `nombre_declarado`, `navegador`, `sistema`, `activada_en`, columnas de origen/cambio y versión (§3.1) |
| 3 | §3.3 «El canal comprueba que el `X-Dispositivo` sea el de la sesión y que la PC siga `activa`» | Cierto, pero el canal además valida que el **tipo de PC admita el módulo de la ruta** (403 `syn.dispositivo.modulo_no_admitido`) y que la sucursal de la PC coincida con la de la sesión (`CanalDePeticionesMiddleware.cs:93-96, 123-126`) |
| 4 | §3.2 solo describe el inicio de sesión con desafío | **También la renovación de sesión** exige desafío y firma nuevos en cada renovación (`sesion.servicio.ts:487-505`; `CasosDeUsoDeSesion.cs:304-308`), y renovar desde otra PC cierra la sesión (332-337) |
| 5 | §3.4 «protección contra revocar la PC propia (`RutasDeDispositivos.cs:29-37`)» | Esas líneas son el mapeo de rutas. La protección está en `CasosDeUsoDeDispositivos.cs:177-180` y aplica a **suspender y revocar** (no a reactivar) |
| 6 | No menciona límites de intentos | Existen: 5 fallos por origen o por código en 15 min → 15 min de espera para la activación; límite de desafíos sin contestar por origen (429); 20 desafíos vivos por PC (§5) |
| 7 | §3.3 «La última actividad se anota como máximo cada 5 minutos» | Correcto; precisión: solo si `estado='activa'` y se anota después de verificar que la sesión es de esa PC, y no cambia `version` (`Repositorios.cs:95-103`; `CanalDePeticionesMiddleware.cs:98-103`) |
| 8 | §5 «El 429 (demasiados desafíos) cae en el mensaje genérico aunque el texto existe» | Confirmado: `falloDePosesion` devuelve `servidor` para cualquier estado que no sea 0 o 403 (`dispositivo.servicio.ts:272-277`) mientras `syn.mensajes.ts:6-7` tiene el texto |
| 9 | §3.1 «Para la primera PC existe `codigo-primera-pc`» | Cierto; detalle: si el nombre ya existe como PC pendiente del mismo tipo, **regenera el código** y anula el anterior; con PC activa en la sucursal exige `--confirmar` (`CasosDeUsoDeActivacion.cs:365-407`) |
| 10 | §3.4 «No existe todavía: … historial de accesos por PC» | Parcialmente: la bitácora sí registra por PC las acciones `alta/activar/suspender/reactivar/revocar` (entidad `pc`), pero los rechazos de posesión quedan en `core_sesion` con `dispositivo_id` NULL (`CasosDeUsoDeSesion.cs:98`), y las sesiones aceptadas sí llevan `dispositivo_id` |
| 11 | §4 «Cambiar de navegador… crea otra PC registrada» | Correcto en el código; el administrador no tiene forma de saber que dos PC son la misma máquina (§8) |
| 12 | §6 «La terminal de desarrollo con token fijo solo existe en Development y Pruebas» | Confirmado (`AnfitrionSucursal.cs:55-60`) |
| 13 | §4 cita `dispositivo.servicio.ts:149-164` y `activar-pc.html:12-15` | La primera referencia coincide; el aviso genérico de la pantalla está hoy en `activar-pc.html:60-63` (el texto es «Pide al administrador un código… Vale 15 minutos y se usa una sola vez»; no explica navegador/perfil/dirección, como dice el documento previo) |

---

## 10. Riesgos o huecos observados (sin proponer implementación)

1. **IP detrás de proxy**: si el servidor se publica detrás de un proxy inverso, `RemoteIpAddress` sería la IP del proxy (no hay `ForwardedHeaders`), y todos los clientes compartirían un único «origen»: 5 fallos de cualquiera bloquearían la activación y los desafíos de todos. Con Kestrel directo no aplica. Despliegue real no verificado.
2. **Denegación de servicio por límite**: durante la espera de 15 minutos ni el código correcto sirve; alguien en la red local puede provocar la espera del origen (el suyo) o, conociendo/adivinando un código, del código (5 intentos con el mismo número).
3. **Código de 8 dígitos sin sal**: el espacio es 10^8; con la tabla `syn_codigo_activacion` filtrada, los resúmenes de códigos vigentes se recuperan al instante (vigencia de 15 minutos mitiga). Los códigos usados o vencidos permanecen en la tabla sin purga.
4. **`X-Dispositivo` no es secreto y `/syn/desafios` no pide sesión**: quien conozca el UUID de una PC activa puede pedir desafíos y obtener su estado (`suspendida`/`revocada`/`no-reconocida`) y, desde varios orígenes, llenar el tope de 20 desafíos vivos por PC, expulsando el desafío legítimo en curso (`Repositorios.cs:139-142`); el límite por origen (5/15 min) lo frena por origen pero no por PC.
5. **Rechazos sin PC en el historial**: un rechazo de posesión no deja `dispositivo_id` en `core_sesion` aunque la PC sea conocida (`CasosDeUsoDeSesion.cs:98`); investigar intentos desde una PC concreta no es posible por ahí.
6. **`nombre_declarado` huérfano**: se guarda y nunca se muestra ni se consulta; la persona cree dar un nombre útil al administrador, que no lo ve.
7. **PCs huérfanas**: borrar datos del navegador deja la PC `activa` en el servidor sin rastro; no hay caducidad por inactividad ni alerta (solo la columna «Última actividad» en `pcs.ts:148-154`). Cada reactivación en otro navegador suma una fila más.
8. **Sin rotación ni caducidad de claves**: una PC activa lo es indefinidamente; la clave privada es no extraíble, pero cualquier código que corra dentro del origen de la aplicación puede firmar con ella (propiedad de WebCrypto/IndexedDB; el código de la aplicación es el único que la usa, `dispositivo.servicio.ts:123, 241`).
9. **Un mismo par de claves no se impide duplicar**: no hay restricción única sobre `clave_publica` (`0001:66`); el navegador no lo haría, pero el servidor lo aceptaría desde un cliente alterado con un código válido.
10. **Persistencia del almacén**: no se solicita `navigator.storage.persist()` (no encontrado); el navegador podría desalojar IndexedDB y obligar a una activación nueva (no verificado en ejecución).
11. **Bitácora de `activar` sin actor claro**: no hay usuario (el código se entrega fuera de banda) y el `dispositivo_id` depende de cómo se llene `Auditoria` en rutas sin sesión, que no verifiqué; riesgo de trazabilidad incompleta de quién entregó el código a quién.
12. **Administración limitada**: sin cambio de nombre ni de tipo de una PC ya creada, sin listar por sucursal distinta a la de la sesión (`Repositorios.cs:58`), sin asociar varias PC a una máquina física. Es el estado actual, no un error.
13. **Mensaje 429 genérico en la interfaz** (ya señalado en el documento previo; confirmado).

## Lo que no pude verificar
- Ejecución real de cualquier flujo (no corrí servidor, base ni pruebas; las pruebas de integración de SYN existen en `B/Pruebas/Integracion/Sincronizacion/` y no las leí en detalle).
- Cómo se llena `operacion.Auditoria` (usuario y dispositivo) en rutas sin sesión, y por tanto el contenido exacto de `usuario_id` y `dispositivo_id` en la bitácora de la acción `activar`.
- Si el despliegue usa un proxy inverso delante de Kestrel, o si hay `appsettings` con `AllowedHosts`.
- El contenido de `pcs.html`, `pc-nueva.ts` y `codigo-pc.ts` (se leyó `pcs.ts` y la lógica de servicio).
- Qué módulo exacto declara cada ruta de SYN en el canal (asumo, por `ModulosSiempreAdmitidos` en `CanalDePeticionesMiddleware.cs:30-34, 179-182`, que es `syn` y por eso se admite en cualquier tipo de PC).
