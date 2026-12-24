# Autorización por equipo físico: propuesta única para PC y móviles

Dec 23, 2026 · Will Ortega

Cada PC, teléfono o tableta se autoriza una vez con un código y sigue autorizado hasta que un administrador lo suspenda o lo revoque. La identidad se guarda en el sistema operativo del equipo, no en el navegador.

## La decisión

Cada equipo lleva su propio certificado, guardado en Windows, iOS o Android, y el servidor guarda solo la huella de ese certificado. Es un solo mecanismo para todos los equipos.

- **PC con Windows:** un administrador ejecuta un guion una vez con un código de 8 dígitos. Desde ahí, Edge y Chrome entran sin pedir nada, en la cuenta de Windows que siempre usa esa PC.
- **Teléfono o tableta:** se escribe el código una vez en una página del sistema y se instala el certificado que entrega. En iPhone y iPad se usa con Safari; en Android, con Chrome.
- **Servidor:** en cada petición compara la huella con la lista de equipos. Si el equipo está suspendido o revocado, responde 403 en ese momento.
- **Sin vencimiento:** el certificado lleva la fecha estándar de «no vence» (año 9999). Lo único que retira el acceso es un administrador.

La persona sigue entrando con su usuario y contraseña. El equipo autorizado es un segundo candado, no sustituye al primero.

Este documento reemplaza a los once archivos como base de trabajo. Es una propuesta: Will retomó la línea el 23 de diciembre de 2026 solo para la prueba de la fase 0. El sistema no se programa hasta que él lo indique (DEC-301).

## Lo que decide Will

Los puntos 1 a 4 ya están decididos. Del 5 falta decidir la programación, con los resultados de la prueba.

1. **Límites en teléfonos.** Decidido por Will el 23 de diciembre de 2026: solo Safari en iPhone y iPad, y solo Chrome en Android, con un toque para elegir el certificado cada vez que se reinicie. No se hace app propia.
2. **«Revocado» deja de ser definitivo.** Decidido por Will el 23 de diciembre de 2026: un equipo revocado puede volver con un código nuevo y conserva nombre, caja e historial. Cambia ADR-016, que hoy lo impide.
3. **Las 72 horas sin conexión.** Decidido por Will el 23 de diciembre de 2026: se quitan. El servidor está en la sucursal, así que el equipo se valida aunque no haya internet, sin límite de horas.
4. **El certificado del servidor no debe vencer.** Pedido por Will el 23 de diciembre de 2026. iPhone rechaza certificados de servidor de más de 825 días, así que lleva fecha pero el servidor lo renueva solo. Nadie corre el instalador ni toca los equipos. Cambia DEC-212, N-04, que dejó la renovación a mano.
5. **Retomar la línea.** Retomada por Will el 23 de diciembre de 2026 solo para la prueba, con una PC en su cuenta de siempre, un iPhone y un Android. Levantar la pausa de DEC-301 para programar sigue abierto.

## Qué es el equipo físico en cada plataforma

Se autoriza el equipo, no el navegador ni la persona. Se reconoce porque tiene una llave privada que solo está en él.

|  | PC con Windows | iPhone y iPad | Android |
| --- | --- | --- | --- |
| Dónde nace la llave | En la PC | En el servidor de la sucursal, que la entrega una vez y no la guarda | En el servidor de la sucursal, que la entrega una vez y no la guarda |
| Dónde queda | Almacén de certificados de su cuenta de Windows, no exportable; en el TPM si la PC tiene | Llavero del sistema, instalada como perfil | Almacén de credenciales del sistema |
| Quién la usa | Edge y Chrome, en esa cuenta | Safari | Chrome |
| Qué guarda el servidor | Huella SHA-256 del certificado | Huella SHA-256 del certificado | Huella SHA-256 del certificado |

**Por qué basta una cuenta de Windows.** En cada PC siempre se usa la misma, según Will (23 de diciembre de 2026). Edge y Chrome leen los certificados de la cuenta abierta, así que el certificado se crea ahí y no hace falta ninguna pieza más. Lo que se da de alta, se suspende y se revoca sigue siendo la PC. Si alguien abre otra cuenta en ella, el sistema no entra; se vuelve a la de siempre.

**Por qué no se guarda en la aplicación web.** Una PWA guarda su llave en el almacenamiento del navegador. Se pierde al borrar los datos o quitar la aplicación, y no cumple «el código no puede vivir en el navegador».

No se usan como identidad la MAC, la IP, el nombre de Windows ni las cookies.

## Cómo se usa

### Autorizar una PC

1. El administrador da de alta el equipo con nombre, tipo y sucursal, y genera el código. La empresa sale de la sucursal.
2. En la PC, con su cuenta de Windows de siempre, se ejecuta `autorizar-equipo.ps1` con la dirección del servidor y el código. Windows pide permiso de administrador una vez.
3. El guion instala la confianza en el servidor (lo que hoy hace `confiar-pc`), crea la llave, registra el equipo y configura Edge y Chrome.
4. Se cierran todas las ventanas del navegador, se abre el sistema y aparece el inicio de sesión.

Para la primera PC de una sucursal, el código sale del comando que ya existe, `codigo-primera-pc`.

### Autorizar un teléfono o tableta

1. El administrador da de alta el equipo como `movil` o `tableta` y genera el código.
2. Se instala en el teléfono el certificado de confianza de la sucursal y se comprueba su huella. En iPhone además se activa en Ajustes, General, Información, Ajustes de confianza de certificados.
3. En Safari o Chrome se abre `/autorizar-equipo`, sin avisos de seguridad, y se escribe el código.
4. La página muestra una contraseña de un solo uso y descarga el certificado del equipo. Se instala con esa contraseña.
5. Se borra el archivo descargado, se cierra el navegador y se vuelve a abrir el sistema.

El paso 2 va siempre antes que el 3: sin esa confianza, la descarga no estaría protegida. En iPhone, si se agrega un icono a la pantalla de inicio, se apaga «Abrir como app web» para que abra en Safari.

### Uso diario

Se abre el navegador, se escribe usuario y contraseña, y se trabaja. El equipo no pide código ni PIN. Funciona sin internet mientras haya red con el servidor de la sucursal.

### Administrar equipos

| Acción | Qué pasa | Para volver a usarlo |
| --- | --- | --- |
| Suspender | 403 en la petición siguiente | Un clic en Reactivar, sin tocar el equipo |
| Revocar | 403 en la petición siguiente y se cierran sus sesiones | Autorizar de nuevo con otro código |
| Autorizar de nuevo | Un código nuevo sobre el mismo equipo; al usarlo, la identidad anterior deja de servir | Conserva nombre, caja e historial |
| Reasignar de sucursal | El registro pasa a la otra sucursal con la misma identidad, sin código nuevo | El equipo debe confiar en el servidor de la sucursal nueva |
| Editar | Cambia nombre o tipo | No afecta la autorización |

«Autorizar de nuevo» sirve también para una PC formateada, un teléfono cambiado y los equipos que hoy usan el método del navegador. Un equipo suspendido primero se reactiva o se revoca. Si se suspende la sucursal, sus equipos no abren sesiones, como hoy.

## Cuándo persiste y cuándo se autoriza de nuevo

«Por probar» marca lo que solo se puede asegurar en un equipo real; todo eso está en la fase 0.

| Qué pasa | PC con Windows | iPhone y iPad | Android |
| --- | --- | --- | --- |
| Cerrar el navegador, apagar y encender | Sigue | Sigue | Sigue, con un toque para elegir el certificado |
| Borrar historial, cookies o datos del sitio | Sigue | Sigue (por probar) | Sigue (por probar) |
| Cambiar de navegador | Sigue entre Edge y Chrome | Solo Safari | Solo Chrome |
| Entrar con otra cuenta de Windows | No entra; se vuelve a la cuenta de siempre | No aplica | No aplica |
| Cambiar la contraseña de Windows | Sigue | No aplica | No aplica |
| Un administrador restablece esa contraseña sin la anterior | Puede pedir código nuevo (por probar) | No aplica | No aplica |
| Borrar y crear de nuevo la cuenta de Windows | Código nuevo | No aplica | No aplica |
| Cambia la IP o la dirección del servidor | Sigue; el navegador puede preguntar qué certificado usar | Sigue | Sigue |
| Se renueva el certificado del servidor | Sigue | Sigue (por probar) | Sigue (por probar) |
| Suspender y reactivar | Sigue | Sigue | Sigue |
| Reasignar a otra sucursal | Sigue; hay que confiar en el servidor nuevo | Igual que la PC | Igual que la PC |
| Quitar el bloqueo de pantalla | No aplica | Por probar | Por probar |
| Quitar el certificado o el perfil | Código nuevo | Código nuevo | Código nuevo |
| Formatear o restablecer de fábrica | Código nuevo | Código nuevo | Código nuevo |
| Cambiar de equipo, aun restaurando un respaldo | Código nuevo | Código nuevo | Código nuevo (por probar) |
| Cambiar la tarjeta madre o borrar el TPM | Código nuevo | No aplica | No aplica |

Cambiar la dirección del servidor exige, como hoy, que su certificado HTTPS cubra la dirección nueva. Eso no toca la autorización del equipo.

## Cambios en el sistema

Se trabaja sobre lo que ya existe: Angular, ASP.NET Core con Kestrel, MySQL 8.4 y un servidor por sucursal. No hay tablas ni servicios nuevos.

### Datos (migración `syn/0028` o la siguiente libre)

| Tabla | Cambio |
| --- | --- |
| `syn_dispositivo` | `huella BINARY(32) NULL`: SHA-256 del certificado |
| `syn_dispositivo` | `proteccion VARCHAR(10) NULL`: `tpm`, `software` o `archivo` (móviles) |
| `syn_dispositivo` | `huella_vigente`, columna generada y única: la huella si el equipo no está revocado (mismo patrón que `nombre_vigente`) |
| `syn_dispositivo` | `ck_syn_dispositivo_clave` acepta `clave_publica` o `huella` en un equipo activo o suspendido |
| `syn_tipo_dispositivo` | Tipos `movil` y `tableta`, con todos los módulos (`*`): limita el rol de la persona |
| `syn_codigo_activacion` | Sin cambio |

`syn_dispositivo.id` es el `terminal_id`: identifica al equipo y no cambia al autorizarlo de nuevo. La empresa y la sucursal ya están en la tabla. La huella anterior queda en la bitácora.

### Rutas

| Ruta | Estado | Qué hace |
| --- | --- | --- |
| `POST /syn/activacion/equipo` | Nueva | Recibe código, nombre del equipo, sistema y protección. La huella se toma del certificado de la conexión, nunca del cuerpo |
| `POST /syn/activacion/movil` | Nueva | Recibe código y plataforma. Crea la llave y el certificado, guarda la huella y devuelve una contraseña y una dirección de descarga |
| `GET /syn/activacion/movil/{ficha}` | Nueva | Entrega el archivo una sola vez, durante 5 minutos: perfil para iOS, `.p12` para Android |
| `GET /syn/equipo` | Nueva | Dice si este equipo está autorizado, su nombre y sucursal, o el motivo |
| `PATCH /syn/dispositivos/{id}` | Nueva | Edita nombre y tipo |
| `DELETE /syn/dispositivos/{id}/codigo` | Nueva | Anula el código vigente |
| `POST /syn/dispositivos/{id}/codigo` | Cambia | Admite equipos pendientes, activos y revocados |
| `POST /syn/dispositivos/{id}/revocar` | Cambia | Además cierra las sesiones del equipo |
| `POST /core/sesiones` y `/renovar` | Cambian | Con certificado reconocido no piden desafío ni firma |

Las dos activaciones conservan las reglas actuales: 8 dígitos, un uso, 15 minutos, 5 intentos fallidos en 15 minutos por origen y por código, y la misma respuesta 422 en todos los casos. El portal central ya tiene alta, otro código, suspender, reactivar, revocar, renombrar e historial por PC; la orden `altaPc` también debe admitir un equipo activo o revocado.

### Servidor

- Kestrel usa `ClientCertificateMode.AllowCertificate`: pide el certificado y deja pasar a quien no lo tiene, para poder mostrar la pantalla de activación.
- La validación de TLS acepta certificados autofirmados. Quién entra lo decide la huella registrada, no una autoridad que firme.
- Un `IVerificadorDispositivo` nuevo busca el equipo por la huella de la conexión y declara `BastaParaAbrirSesion = true`. El puerto ya existe; solo hay que pasarle la huella en vez del encabezado.
- Un equipo con huella no se acepta por `X-Dispositivo`. Ese encabezado queda solo para los equipos que aún usan el método del navegador.
- El certificado y la llave de un móvil viven en memoria hasta la descarga. Nunca van a disco, base ni registro.
- Cerrar sesiones al revocar se pide a CORE por un puerto nuevo en `Core.Contratos`, en la misma transacción.

Los móviles usan una llave RSA de 2048 bits, el tipo que Apple documenta, y un `.p12` con cifrado 3DES, que aceptan también las versiones viejas de iOS y Android. La contraseña de un solo uso tiene al menos 12 caracteres al azar.

### Certificado HTTPS del servidor

- **Renovación automática:** una tarea diaria del sistema emite un certificado nuevo de 730 días cuando al actual le quedan menos de 60. Usa la misma autoridad local, así que los equipos no notan nada.
- **Permisos:** la tarea corre como SYSTEM o root, igual que el respaldo. El servicio web nunca lee la llave de la autoridad.
- **Sin reinicio:** Kestrel elige el certificado en cada conexión con `ServerCertificateSelector`. El servicio carga el archivo nuevo al detectarlo; si no se puede abrir, sigue con el anterior y lo registra.
- **Aviso:** se conserva el amarillo a los 30 días (DEC-214). Solo aparecerá si la renovación lleva un mes fallando.
- **Autoridad local:** en instalaciones nuevas se crea sin vencimiento (año 9999) en vez de 10 años, si la fase 0 confirma que iPhone, Android y Windows la aceptan. Si no, se queda en 10 años.
- **Instalaciones existentes:** conservan su autoridad de 10 años. Cambiarla obliga a instalar la confianza otra vez en cada equipo; conviene hacerlo en la misma visita en que se autoriza, porque el guion ya la instala.

### Guion de Windows

`autorizar-equipo.ps1` se agrega junto a `confiar-pc.ps1`. Lo esencial, todavía sin ejecutar en Windows:

```powershell
# Debe correr en la cuenta de Windows que tiene abierto el escritorio.
$sesion = (Get-Process -Id $PID).SessionId
$escritorio = Get-CimInstance Win32_Process -Filter "Name='explorer.exe' AND SessionId=$sesion" |
  Select-Object -First 1 | Invoke-CimMethod -MethodName GetOwnerSid
$actual = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
if ($escritorio.Sid -ne $actual) {
  throw 'Abre este guion en la cuenta de Windows de siempre, sin «Ejecutar como administrador».'
}

# Solo la confianza y las políticas se hacen con permiso de administrador.
Start-Process powershell.exe -Verb RunAs -Wait -ArgumentList $argumentosPreparar

# Llave de esta PC, no exportable, en la cuenta que se usa.
$cert = New-SelfSignedCertificate -Type Custom `
  -Subject "CN=Equipo-$corto, O=Plataforma-Equipos" `
  -CertStoreLocation 'Cert:\CurrentUser\My' `
  -Provider 'Microsoft Platform Crypto Provider' `
  -KeyAlgorithm ECDSA_nistP256 -CurveExport CurveName `
  -KeyUsage DigitalSignature -KeyExportPolicy NonExportable `
  -NotAfter ([datetime]'9999-12-30') `
  -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.2')

# Registro: la conexión TLS prueba que esta PC tiene la llave.
Invoke-RestMethod "$Direccion/api/v1/syn/activacion/equipo" -Method Post `
  -Certificate $cert -ContentType 'application/json' -Body $datos
```

1. Si no hay TPM o falla, repite con `Microsoft Software Key Storage Provider` y registra `software`.
2. Si el servidor rechaza el código, borra el certificado que creó.
3. La parte con permiso de administrador es el mismo guion en modo preparar: instala la confianza y escribe las políticas. No crea certificados de equipo, así que se puede aprobar con cualquier cuenta de administrador.
4. Antes de usar el código comprueba que la PC ya confía en el servidor. Si se canceló el permiso, se detiene y el código sigue vigente.
5. Escribe la política `AutoSelectCertificateForUrls` de Edge y Chrome para la dirección de la sucursal, con filtro por `O=Plataforma-Equipos`, sin borrar las entradas que ya existan.
6. Al autorizar de nuevo, crea una llave nueva y quita la anterior.

**PC sin dominio.** Chrome lee esa política del registro y, fuera de un dominio, solo bloquea las marcadas como sensibles; esta no lo está. Microsoft avisa en cada política de Edge que exige dominio, y en esta no lo hace. No es una garantía escrita, así que se prueba en la fase 0. Si no funcionara, el navegador mostraría una ventana con el certificado de la PC y habría que aceptarlo, se espera que una vez cada que se abre el navegador.

### Pantallas

- Al abrir, la aplicación llama a `GET /syn/equipo`. Si el equipo está autorizado muestra el inicio de sesión; si no, el mensaje que corresponde.
- `/autorizar-equipo` es nueva y solo atiende teléfonos y tabletas. En una PC explica cómo ejecutar el guion.
- Administración, Equipos: lista por sucursal, tipo y estado, con última actividad, protección y código vigente con su hora de vencimiento. Acciones: las de la tabla «Administrar equipos» e historial.

## Mensajes de pantalla

| Motivo | Texto |
| --- | --- |
| PC sin identidad | Esta computadora no está autorizada. Si abriste otra cuenta de Windows, vuelve a la de siempre. Si no, pide un código al administrador y ejecuta «Autorizar equipo». |
| Teléfono sin identidad | Este dispositivo no está autorizado. Pide un código al administrador y escríbelo aquí. |
| iPhone en otro navegador | En este iPhone el sistema se abre con Safari. |
| Suspendido | Este equipo está suspendido. Pide al administrador que lo reactive. No necesitas un código. |
| Revocado | Se retiró la autorización de este equipo. Para usarlo otra vez, pide un código nuevo. |
| No reconocido | El certificado de este equipo no está registrado en esta sucursal. Pide ayuda al administrador. |
| Código no válido | El código no es válido o ya venció. Pide uno nuevo. |
| Demasiados intentos (429) | Hubo demasiados intentos. Espera 15 minutos y vuelve a probar. |

El mensaje de código no dice si estaba vencido, usado o equivocado, para no ayudar a quien intente adivinarlo. Si el equipo se suspende o revoca con una captura abierta, la captura se conserva, como hoy (DEC-090).

## Límites

- **La protección en teléfonos es menor que en PC.** La llave viaja una vez dentro de un archivo. Quien copie ese archivo y su contraseña antes de que se borren podría instalarlos en otro teléfono. Si se sospecha, se autoriza de nuevo y el anterior deja de servir.
- **iPhone y iPad dependen de Safari.** Los otros navegadores no usan certificados instalados por perfil. La app web instalada en la pantalla de inicio no tiene soporte documentado.
- **Android pide un toque.** Chrome no elige solo un certificado instalado a mano y vuelve a preguntar cada vez que se reinicia.
- **Formatear, restablecer o cambiar de equipo siempre pide código.** La llave no se puede recuperar; por eso tampoco se puede copiar.
- **En PC, la autorización vive en una cuenta de Windows.** Otra cuenta de la misma PC no entra. Si esa cuenta se borra, o si se decide usar otra, se autoriza de nuevo con un código y la PC conserva su registro.
- **Sin TPM la protección es menor.** La llave se marca como no exportable, pero alguien con acceso a esa cuenta y herramientas especiales podría copiarla.
- **Quien use una PC autorizada usa su autorización.** Es lo que significa autorizar el equipo. A la persona la distinguen su usuario y su rol.
- **Revocar desde el portal central espera a la sucursal.** Si la sucursal no tiene conexión, la orden se cumple cuando vuelve. Desde la propia sucursal es inmediato.
- **La confianza en el servidor puede vencer a los 10 años.** Pasa en las instalaciones que ya existen, y en las nuevas solo si los teléfonos no aceptan una sin vencimiento. Al cambiarla se instala otra vez en cada equipo, sin volver a autorizarlo.
- **El modo de emergencia espera a la fase 3.** Hasta entonces, un equipo con el método nuevo no puede abrir sesión en el central cuando su sucursal está caída.
- **Firefox, Linux y Mac** quedan fuera de la primera versión.

## Contradicciones entre los archivos

| Tema | Qué decían | Queda así | Por qué |
| --- | --- | --- | --- |
| Qué se autoriza | El navegador (hoy, v2, v3, v4), la app instalada (adaptación) o la máquina (certificado, análisis 1 y 2) | La máquina | Es el requisito: una vez por equipo |
| Identidad en PC | Llave en el navegador, certificado, o `POS.DeviceAgent` | Certificado en la cuenta de Windows de la PC | Sirve a Edge y Chrome sin un programa residente; `POS.DeviceAgent` no existe en el repositorio |
| Identidad en móvil | PWA instalada, o app nativa con Secure Enclave y Keystore | Certificado instalado en el sistema | La PWA no persiste al borrar datos; la app nativa está excluida |
| Vencimiento | Nunca, 2 años, o 90 días con máximo de 365 | Nunca | Lo pide el análisis 2; el control es revocar |
| Quién firma el certificado | La autoridad de la sucursal | Nadie: se registra su huella | Evita otra llave que cuidar y permite cambiar de sucursal |
| Revocar | Definitivo (ADR-016, v4) o reversible (v2, análisis 2) | Vuelve con código nuevo | Lo decidió Will; no se pierde el historial |
| Código | 8 dígitos o `XXXX-XXXX` | 8 dígitos | Ya existe y se dicta fácil |
| Vigencia del código | 10 o 15 minutos | 15 minutos | Es el valor actual, y el análisis 1 lo respeta |
| Pista del código | Mostrar los últimos 4, o nada | Nada: se ve el equipo y la hora de vencimiento | Cuatro dígitos conocidos dejan solo 10,000 combinaciones |
| Límite de intentos | 10 por minuto o 5 en 15 minutos | 5 en 15 minutos | Es el actual y es más estricto |
| Error al activar | Con motivo o uniforme | Uniforme en el código, con motivo en el equipo | No ayuda a adivinar y sí orienta a la persona |
| Terminal | Tabla aparte o el mismo dispositivo | El mismo dispositivo | `syn_dispositivo.id` ya cumple esa función |
| Caja | Ligada a la autorización o no | No | El módulo POS ya guarda qué PC usa cada caja |
| Varias credenciales por equipo | Una por navegador o una sola | Una sola | La identidad ya no depende del navegador |
| PIN | «No aplica» y a la vez un inicio de sesión con PIN | No hay PIN | El inicio de sesión sigue con usuario y contraseña |
| Desafío y firma | Paso propio en cada inicio | Lo hace la conexión TLS | El protocolo ya comprueba la llave en cada conexión |
| Quién aprueba | El código basta, o solicitud con una o dos aprobaciones | El código basta | Lo genera un administrador: ya es la aprobación |
| Revocar el equipo propio | Prohibido o con confirmación | Prohibido | Regla vigente (DEC-091); evita quedarse fuera |
| Plataforma técnica | La de hoy, o PostgreSQL y Redis (v4) | La de hoy | Es la que usa el repositorio |

## Qué se dejó fuera

| Fuera | De dónde venía | Por qué |
| --- | --- | --- |
| Vencimiento, avisos, renovación y suspensión por inactividad | v3, v4 | Contradicen que la autorización persista |
| Doble aprobación, límite de equipos por usuario, horarios y rangos de IP | v4 | No hacen falta para autorizar un equipo |
| Redis, DPoP, tokens nuevos y políticas configurables | v3, v4 | La sesión actual ya se valida en cada petición |
| App Attest, Key Attestation y Play Integrity | v3, v4 | Solo funcionan con una app nativa |
| Bitácora encadenada con hashes | v3, v4 | La bitácora actual ya registra cada cambio |
| `installation_id` y tabla de credenciales | v2, adaptación, análisis v2 | Un equipo tiene una sola identidad |
| Servicio residente en Windows | Análisis 1, propuesta de certificado | El certificado logra lo mismo con menos piezas |
| Llave compartida entre cuentas de Windows | DEC-277, punto por aclarar | En cada PC siempre se usa la misma cuenta |
| PIN y verificador sin conexión | Ejemplo, análisis 2 | El propio análisis 2 dice que no aplican |
| Código de barras o QR | Ejemplo, v2, adaptación | Ocho dígitos se escriben rápido; se puede agregar después |
| Borrar ventas y catálogo locales al mover un equipo | Ejemplo, v2 | La aplicación no guarda esos datos en el equipo |
| Permiso de 72 horas sin conexión | Diseño del 15 de diciembre | El equipo se valida con el servidor de la sucursal, sin internet |

## Fases y pruebas

La fase 0 va primero porque de ella depende el diseño. Cada fase se entrega y se revisa antes de seguir.

### Fase 0. Prueba en equipos reales

Un servidor de prueba fuera del proyecto, sin datos reales, que solo diga qué huella recibió.

- [ ] PC: el certificado de la cuenta funciona en Edge y Chrome, con una cuenta sin permisos de administrador
- [ ] PC: lo mismo con la llave en el TPM y sin TPM
- [ ] PC sin dominio: Edge y Chrome eligen solos el certificado; si no, contar cada cuánto preguntan
- [ ] PC: aprobar el permiso con otra cuenta de administrador y comprobar que el certificado queda en la cuenta de siempre
- [ ] PC: cambiar la contraseña de Windows y, aparte, restablecerla desde otra cuenta de administrador; ver si el certificado sigue, con TPM y sin TPM
- [ ] PC: borrar datos del navegador, reiniciar, ventana privada y entrar por IP y por nombre
- [ ] iPhone: instalar la confianza y el perfil, entrar con Safari, borrar datos, reiniciar y repetir a los 8 días
- [ ] Android: instalar la confianza y el `.p12`, entrar con Chrome, contar los avisos, borrar datos, reiniciar y repetir a los 8 días
- [ ] Teléfonos: quitar el bloqueo de pantalla y comprobar si el certificado sigue
- [ ] Servidor en Windows y en Linux: aceptar un certificado autofirmado sin vencimiento
- [ ] iPhone, Android y Windows: aceptar una autoridad local sin vencimiento, con su límite de nombres, y seguir entrando después de renovar el certificado del servidor

Si falla la primera, se detiene y se decide si conviene instalar un servicio local. Si falla un teléfono, esa plataforma se detiene y Will decide cómo seguir con el resultado a la vista; el resto continúa.

Ya se comprobó en un servidor de ensayo con Linux y .NET 10: acepta el certificado autofirmado con fecha 9999 en TLS 1.2 y 1.3, rechaza uno ajeno y la falta de certificado, y al revocar corta la petición siguiente dentro de la misma conexión. También cambió el certificado del servidor sin reiniciar, firmado por una autoridad con fecha 9999. No se probó Windows, ningún navegador ni ningún teléfono.

### Fase 1. Servidor y PC

ADR-018 y enmienda de SPEC-SYN-001, migración, activación de PC, reconocimiento por huella, guion de Windows, mensajes, autorizar de nuevo, cierre de sesiones al revocar y renovación automática del certificado del servidor. Los equipos actuales siguen funcionando hasta que se les autoriza de nuevo; en ese momento se borra su clave pública del navegador. Si una misma PC aparece varias veces, una por navegador, se conserva un registro y se revocan los demás.

### Fase 2. Teléfonos y tabletas

Tipos nuevos, `/autorizar-equipo`, entrega única del certificado y guía de instalación con imágenes para iPhone y Android.

### Fase 3. Cambio de sucursal, emergencia y cierre del método anterior

- **Reasignar:** el equipo está suspendido, sin turno de caja abierto y con su sucursal al corriente con el central. El central lo revoca en la sucursal de origen y, cuando esta confirma, lo da de alta activo en la de destino con la misma huella. Hasta esta fase, se da de alta en la otra sucursal con un código.
- **Modo de emergencia:** hoy el central reconoce a la PC por la firma del navegador. Debe reconocerla por la huella, que Caddy pide y pasa al servidor en un encabezado que él mismo sobrescribe siempre. Mientras tanto, una PC autorizada con el método nuevo no puede abrir sesión de emergencia.
- **Cierre:** cuando no quede ningún equipo con el método anterior, se quita la activación dentro del navegador.

### Pruebas que deben pasar

| Caso | Resultado esperado |
| --- | --- |
| Mismo código usado dos veces a la vez | Un solo equipo autorizado |
| Código vencido, usado, anulado o equivocado | El mismo 422 |
| Conexión sin certificado o con uno no registrado | 403 con su motivo |
| Huella enviada en un encabezado o en el cuerpo | Se ignora |
| Equipo con huella que solo manda `X-Dispositivo` | 403 |
| Suspender o revocar con sesión abierta | 403 en la petición siguiente; al revocar, sesión cerrada |
| Guion abierto con otra cuenta de Windows | Se detiene antes de usar el código |
| Autorizar de nuevo un equipo revocado | Mismo id, caja e historial; la huella anterior ya no entra |
| Descargar dos veces el certificado de un móvil | La segunda falla |
| Certificado de un equipo de otra sucursal | 403 |
| Equipo con el método anterior | Sigue entrando |
| Certificado del servidor con menos de 60 días | Se renueva solo, sin reiniciar, y los equipos siguen entrando |
| Archivo del certificado nuevo dañado | Sigue el anterior y queda registrado |

Mutaciones que deben hacer fallar una prueba: no comparar la huella, no mirar el estado en cada petición, aceptar la huella desde un encabezado y no invalidar la huella anterior.

## Instrucciones para Claude Code

1. No programes nada hasta que Will retome la línea y lo diga con sus palabras. DEC-301 la tiene en pausa.
2. Antes de cada fase, comprueba este documento contra `main`. Se revisó contra el commit `e1e17ee` del 23 de diciembre de 2026. Si algo cambió, avisa antes de escribir código.
3. Empieza por la fase 0. Entrega la tabla de resultados y espera la decisión.
4. Registra las decisiones: ADR-018 enmienda los puntos 1, 2, 4 y 6 de ADR-016, SPEC-SYN-001 cambia en §5 a §9, y la renovación automática reemplaza la manual de DEC-212, N-04, también en el LEEME del instalador. Anota que «una vez por equipo» (DEC-277) se cumple porque cada PC usa una sola cuenta de Windows. Confirma que el número ADR-018 siga libre.
5. No agregues nada de «Qué se dejó fuera».
6. Detente y pregunta si una regla vigente choca con este documento.

Puntos de entrada en el código:

| Tema | Archivo |
| --- | --- |
| HTTPS de Kestrel | `Anfitrion.Sucursal/Web/ServidorWeb.cs` |
| Validación en cada petición | `Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs` |
| Puerto de identificación | `Core.Contratos/Dispositivos.cs` |
| Inicio y renovación de sesión | `Core.Aplicacion/CasosDeUsoDeSesion.cs` |
| Activación, códigos y estados | `Sincronizacion.Aplicacion/CasosDeUsoDeActivacion.cs` y `CasosDeUsoDeDispositivos.cs` |
| Transiciones del equipo | `Sincronizacion.Dominio/Dispositivo.cs` |
| Alta por orden del central | `Sincronizacion.Aplicacion/AltaDePcPorOrden.cs` |
| Guion de confianza | `instalador/windows/confiar-pc.ps1` |
| Certificado HTTPS y su renovación | instalador/windows/instalar.ps1 e instalador/linux/instalar.sh |
| Identidad en el navegador, que se retira | `bibliotecas/nucleo/dispositivo/` |

## Fuentes

Consultadas el 23 de diciembre de 2026.

| Qué sostiene | Fuente |
| --- | --- |
| Crear en la cuenta un certificado con llave no exportable, con TPM | [Microsoft, New-SelfSignedCertificate](https://learn.microsoft.com/powershell/module/pki/new-selfsignedcertificate) |
| Una cuenta sin permisos se eleva con las credenciales de un administrador | [Microsoft, control de cuentas de usuario](https://learn.microsoft.com/windows/security/identity-protection/user-account-control/how-user-account-control-works) |
| Edge y Chrome miran solo los certificados de la cuenta | [Prueba de J. Passing](https://jpassing.com/2021/09/27/do-browsers-use-client-certificates-to-authenticate-the-user-the-device-or-both/) (no oficial, 2021) |
| Selección automática en Edge | [Microsoft, AutoSelectCertificateForUrls](https://learn.microsoft.com/en-us/deployedge/microsoft-edge-browser-policies/autoselectcertificateforurls) |
| Selección automática en Chrome; en Android y iOS no usa los certificados del sistema | [Google, AutoSelectCertificateForUrls](https://chromeenterprise.google/policies/auto-select-certificate-for-urls/) |
| Chrome lee las políticas del registro y bloquea sin dominio solo las sensibles | [Chromium, código de políticas en Windows](https://raw.githubusercontent.com/chromium/chromium/main/components/policy/core/common/policy_loader_win.cc) |
| Edge avisa cuando una política exige dominio (ejemplo) | [Microsoft, HomepageLocation](https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/homepagelocation) |
| Al cambiar la contraseña de Windows, las llaves de la cuenta se conservan | [Microsoft, protección de datos de Windows (2001)](<https://learn.microsoft.com/en-us/previous-versions/ms995355(v=msdn.10)>) |
| Al restablecerla en una cuenta local se pierde parte de lo protegido; no dice si incluye estas llaves | [Microsoft, restablecer una contraseña local](<https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2008-r2-and-2008/cc742463(v=ws.11)>) |
| Pedir el certificado sin exigirlo | [Microsoft, ClientCertificateMode](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.server.kestrel.https.clientcertificatemode) |
| Fecha estándar para «no vence» | [RFC 5280, 4.1.2.5](https://datatracker.ietf.org/doc/html/rfc5280) |
| Formatos de certificado y confianza manual en iPhone | [Apple, certificados](https://support.apple.com/en-au/guide/deployment/depb5eff8914/web) |
| Lo instalado por perfil no pasa a otro iPhone | [Apple, protección del llavero](https://support.apple.com/guide/security/secb0694df1a) |
| Requisitos del certificado del servidor en iPhone (el actual de 730 días cumple el máximo de 825) | [Apple, certificados TLS](https://support.apple.com/es-lamr/103769) |
| «Abrir como app web» se puede apagar | [WebKit, Safari 26](https://webkit.org/?p=17333) |
| Borrado automático de datos de sitios | [WebKit, política de almacenamiento](https://webkit.org/?p=14403) |
| Bloqueo de pantalla para instalar certificados en Android | [Google, ayuda de Pixel](https://support.google.com/pixelphone/answer/2844832?hl=en) |
| Solo Safari en iPhone; Chrome en Android recuerda hasta reiniciar | [Infotech](https://it-teh.com/en/client-certificate-android-ios/) (no oficial) |
| Pedir el certificado en Caddy | [Caddy, tls](https://caddyserver.com/docs/caddyfile/directives/tls) |
| Kestrel elige el certificado del servidor en cada conexión | [Microsoft, puntos de conexión de Kestrel](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-11.0) |

No se encontró documentación oficial de Apple sobre certificados de cliente en apps web de la pantalla de inicio, ni de Google sobre cada cuánto pregunta Chrome en Android. Por eso ambos puntos están en la fase 0.
