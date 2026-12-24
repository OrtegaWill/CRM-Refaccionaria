# Guía de la fase 0: probar la autorización por equipo en equipos reales

Esta guía es para hacer las pruebas a mano, paso a paso. No hace falta saber programar.
Cada prueba dice **qué hacer**, **qué debe verse si pasa** y **qué anotar** en `RESULTADOS.md`.

Lo que se prueba: que cada PC, Mac o teléfono tenga su propio certificado y que el servidor lo
reconozca por su **huella** (un código largo de letras y números). El servidor de prueba no tiene
datos reales: solo muestra qué certificado recibió.

> Si una prueba se hace en una **máquina virtual**, se anota como **Orientativa**: no vale como
> resultado final. El TPM, el Secure Enclave y los teléfonos solo cuentan en equipos reales.

---

## 0. Antes de empezar (una sola vez)

### 0.1 Qué necesitas

- La carpeta `fase0-equipo` copiada en la computadora que hará de **servidor** (una PC con Windows
  o una con Linux) y en cada PC o Mac que se va a probar.
- En la computadora servidor: el **SDK de .NET 10**. En Windows: abre PowerShell y escribe
  `winget install Microsoft.DotNet.SDK.10`. En Linux: el paquete `dotnet-sdk-10.0`.
- Que todos los equipos (PCs, Mac, teléfonos) estén en la **misma red** (el mismo wifi o cable).
- Una hoja o este archivo para anotar.

### 0.2 Si Windows no deja ejecutar los guiones

Los guiones `.ps1` vienen de internet y Windows puede bloquearlos. Una vez por PC, en PowerShell,
dentro de la carpeta `windows`:

```powershell
Get-ChildItem *.ps1 | Unblock-File
```

Y para ejecutar cada guion se escribe así (ejemplo):

```powershell
powershell -ExecutionPolicy Bypass -File .\estado.ps1
```

### 0.3 Arrancar el servidor de prueba

En la computadora servidor, abre una terminal en la carpeta `fase0-equipo\servidor` y escribe:

```
dotnet run -c Release -- --modo autoridad
```

- La primera vez tarda un poco. Si Windows pregunta por el **Firewall**, marca **Redes privadas**
  y pulsa **Permitir acceso**.
- La ventana muestra:
  - la **huella de CONFIANZA** (anótala: la compararás en cada equipo),
  - las direcciones para abrir, por ejemplo `https://192.168.1.50:8443/` y
    `http://192.168.1.50:8080/confianza`.
- **Deja esa ventana abierta** durante las pruebas. Ahí aparece una línea por cada visita
  (sirve para contar).
- Para detenerlo: `Ctrl+C`.

Hay dos modos:
- `--modo autoridad` (modo B, el normal): una **autoridad local** que no vence firma el
  certificado del servidor. Es el que se usa en casi todas las pruebas.
- `--modo autofirmado` (modo A): el certificado del servidor se firma a sí mismo y vence en el año 9999.
  Solo para comparar (prueba 10). Es probable que el iPhone lo rechace porque Apple no admite
  certificados de servidor de más de 825 días: si pasa, **anótalo**, es un resultado.

Las llaves de prueba se guardan fuera del repositorio, en la carpeta de datos del usuario
(`%LOCALAPPDATA%\fase0-equipo` en Windows, `~/.local/share/fase0-equipo` en Linux).

### 0.4 La página de prueba

Al abrir `https://DIRECCION:8443/` en un navegador se ve:

- **CERTIFICADO RECIBIDO** (verde) con la huella, los **primeros 8** caracteres en grande y el sujeto
  (`O=Plataforma-Equipos`), o
- **SIN CERTIFICADO** (gris): el navegador no mandó ninguno.

Botones:
- **Repetir en la misma conexión**: vuelve a preguntar sin recargar.
- **Revocar mi certificado y probar la siguiente petición**: el servidor marca ese certificado como
  revocado y en la petición siguiente debe responder **403**. Debe decir `PASA: se cortó.`

Para volver a dejarlo entrar después de revocarlo, en la computadora servidor:
`powershell -ExecutionPolicy Bypass -File .\windows\servidor-admin.ps1 reactivar`
(en Linux o Mac: `./servidor/servidor-admin.sh reactivar`).

### 0.5 Preparar cada PC con Windows (con permiso de administrador)

En la PC a probar, en la carpeta `windows`, con la cuenta de siempre:

```powershell
powershell -ExecutionPolicy Bypass -File .\preparar.ps1 -Servidor 192.168.1.50 -Direcciones 192.168.1.50,NOMBRE-DEL-SERVIDOR
```

- Windows pide permiso de administrador. Si la cuenta no es administradora, escribe usuario y
  contraseña de una cuenta que sí lo sea.
- Compara la huella que muestra con la de la ventana del servidor. Si es igual, escribe `si`.
- Instala la **confianza** y escribe la política de Edge y Chrome para que elijan solos el certificado.
- Comprueba en Edge `edge://policy` y en Chrome `chrome://policy` que aparece
  `AutoSelectCertificateForUrls`.

### 0.6 En qué orden hacer las pruebas

1. Prueba 10 (servidor) y prueba 1 (PC) el mismo día. **Si la prueba 1 falla, se detiene todo** y
   se decide si conviene un servicio local.
2. Pruebas 2 a 6 en la misma PC (y en una segunda PC si hay).
3. Pruebas 7, 8 y 9 (teléfonos) y la prueba extra.
4. Prueba 11 al final, porque usa la renovación del certificado del servidor.
5. Las de **Mac** (sección M) cuando haya una Mac a la mano.
6. A los **8 días**: repetir 7 y 8 (y anotar si siguió todo bien).

Al terminar todo: sección **Limpieza**.

---

## Prueba 1. PC: el certificado de la cuenta funciona en Edge y Chrome, con una cuenta sin permisos de administrador

**Qué hacer**
1. Entra a Windows con la cuenta de siempre de esa PC, de preferencia una **sin permisos de administrador**.
2. Haz el paso 0.5 (preparar).
3. En la carpeta `windows`, **sin** "Ejecutar como administrador":
   `powershell -ExecutionPolicy Bypass -File .\crear-certificado-equipo.ps1`
4. Anota los **primeros 8** que muestra.
5. Cierra **todas** las ventanas de Edge y Chrome. Abre Edge en `https://DIRECCION:8443/`.
6. Pulsa **Revocar mi certificado y probar la siguiente petición**. Luego, en el servidor,
   `servidor-admin.ps1 reactivar`.
7. Repite 5 y 6 con Chrome.

**Si pasa**: en los dos navegadores sale **CERTIFICADO RECIBIDO** con los mismos primeros 8 del paso 4,
y el botón de revocar dice `PASA: se cortó.`

**Qué anotar**: si la cuenta es administradora o no, primeros 8, si apareció alguna ventana
(de certificado o de Windows), el resultado de revocar en cada navegador.

## Prueba 2. PC: lo mismo con la llave en el TPM y sin TPM

**Qué hacer**
1. `estado.ps1`: mira la sección **TPM** (si dice que hay TPM listo).
2. `crear-certificado-equipo.ps1 -Proteccion TPM`. Si da error, anota el mensaje.
3. Repite la prueba 1 (pasos 5 a 7) con este certificado.
4. `limpiar.ps1 -SoloCuenta` (borra los certificados de la cuenta, no la confianza).
5. `crear-certificado-equipo.ps1 -Proteccion Software` y repite la prueba 1 (pasos 5 a 7).

**Si pasa**: con los dos certificados sale **CERTIFICADO RECIBIDO**. El guion dice
`Protección: tpm` en el primero y `software` en el segundo.

**Qué anotar**: si la PC tiene TPM, el proveedor que mostró el guion, resultado con cada uno.

## Prueba 3. PC sin dominio: Edge y Chrome eligen solos el certificado; si no, contar cada cuánto preguntan

**Qué hacer**
1. `estado.ps1`: en **En dominio** debe decir `False` (grupo de trabajo). Si dice `True`, anótalo:
   esta prueba se debe repetir en una PC sin dominio.
2. Con la política del paso 0.5 ya puesta, abre la página en Edge y luego en Chrome.
3. Cierra y abre el navegador 3 veces y reinicia la PC una vez.

**Si pasa**: nunca aparece la ventana "Seleccionar un certificado"; entra directo.

**Si no pasa**: anota **cada cuánto** aparece la ventana: ¿cada vez que se abre el navegador?,
¿cada pestaña?, ¿solo una vez? Si en `edge://policy` o `chrome://policy` la política sale con
error o "ignorada", anota el texto exacto.

## Prueba 4. PC: aprobar el permiso con otra cuenta de administrador y comprobar que el certificado queda en la cuenta de siempre

**Qué hacer**
1. En la cuenta de siempre (sin administrador), ejecuta `limpiar.ps1` y apruébalo escribiendo los
   datos de **otra** cuenta, que sí es administradora.
2. Ejecuta `preparar.ps1 ...` (paso 0.5) y apruébalo igual, con la otra cuenta.
3. Ejecuta `crear-certificado-equipo.ps1` (no pide permiso).
4. Abre la página en Edge y Chrome.
5. Cierra sesión, entra con la cuenta administradora y abre la página.

**Si pasa**: en la cuenta de siempre sale **CERTIFICADO RECIBIDO**; en la cuenta administradora
sale **SIN CERTIFICADO** (es correcto: el certificado vive solo en la cuenta de siempre).

**Qué anotar**: resultado en cada cuenta; si el guion se quejó de la cuenta.

## Prueba 5. PC: cambiar la contraseña de Windows y, aparte, restablecerla desde otra cuenta de administrador; ver si el certificado sigue, con TPM y sin TPM

**Qué hacer** (con un certificado TPM y, en otra vuelta, con uno software; ver prueba 2)
1. **Cambio normal**: en la cuenta de siempre, `Ctrl+Alt+Supr`, **Cambiar una contraseña**
   (sabiendo la anterior). Cierra sesión, entra con la nueva, abre la página.
2. **Restablecer sin la anterior**: entra con la otra cuenta administradora, en
   **Administración de equipos > Usuarios locales** (o `net user CUENTA NUEVA_CLAVE`) pon una contraseña
   nueva a la cuenta de siempre. Entra en la cuenta de siempre y abre la página.
   (Si la cuenta es de Microsoft y no local, anótalo: el restablecimiento es distinto.)

**Si pasa**: en los dos casos sigue saliendo **CERTIFICADO RECIBIDO** con los mismos primeros 8.

**Qué anotar**: resultado en cada caso, con TPM y sin TPM. Si falla, el mensaje (por ejemplo,
**SIN CERTIFICADO** o un error del navegador). Esto decide si "restablecer la contraseña pide código nuevo".

## Prueba 6. PC: borrar datos del navegador, reiniciar, ventana privada y entrar por IP y por nombre

**Qué hacer**
1. En Edge y en Chrome: `Ctrl+Shift+Supr`, borrar **todo** (cookies, historial, caché), desde siempre.
2. Reinicia la PC.
3. Abre la página por **IP** (`https://192.168.1.50:8443/`) y por **nombre** (`https://NOMBRE:8443/`).
4. Repite el punto 3 en una ventana **InPrivate** (Edge) y de **incógnito** (Chrome).

**Si pasa**: en todos los casos sale **CERTIFICADO RECIBIDO** con los mismos primeros 8, sin
avisos de seguridad.

**Qué anotar**: cada combinación (navegador, IP o nombre, normal o privada). Si por nombre no abre,
prueba `NOMBRE.local` y anota cuál funcionó. Si aparece la ventana de certificado solo en algún caso, anótalo.

## Prueba 7. iPhone: instalar la confianza y el perfil, entrar con Safari, borrar datos, reiniciar y repetir a los 8 días

**Qué hacer**
1. **Confianza**: en el iPhone, en Safari, abre `http://DIRECCION:8080/confianza`. Compara los
   primeros 8 con los de la ventana del servidor. Pulsa **Descargar** y **Permitir**.
   Ve a **Ajustes > General > VPN y gestión de dispositivos**, toca el perfil y **Instalar**.
   Luego **Ajustes > General > Información > Ajustes de confianza de certificados** y activa
   **Fase0 autoridad local de prueba**.
2. **Certificado del iPhone**: en la computadora servidor ejecuta
   `servidor-admin.ps1 movil -Plataforma ios` (en Linux: `./servidor/servidor-admin.sh movil ios`).
   Muestra una dirección y una **contraseña**. Tienes **5 minutos** y **una sola** descarga.
3. En el iPhone, en **Safari**, abre esa dirección. Debe abrir **sin aviso de seguridad**.
   Permite la descarga. En **Ajustes > Perfil descargado**, **Instalar** y escribe la contraseña.
4. Cierra Safari por completo (deslizar hacia arriba) y abre `https://DIRECCION:8443/`.
   Si pregunta qué certificado usar, elige el de `Movil-ios`.
5. Pulsa revocar (y luego `reactivar` en el servidor).
6. **Borrar datos**: Ajustes > Apps > Safari > **Borrar historial y datos de sitios web**. Abre la página.
7. **Reiniciar** el iPhone. Abre la página.
8. **A los 8 días**, sin tocar nada, abre la página otra vez.
9. Opcional: abre la página en Chrome del iPhone (se espera **SIN CERTIFICADO**; anótalo).

**Si pasa**: en 4, 6, 7 y 8 sale **CERTIFICADO RECIBIDO** con los mismos primeros 8 que dio la orden
`movil`. La segunda descarga del mismo enlace dice que ya se usó.

**Qué anotar**: versión de iOS, cuántas veces preguntó por el certificado, resultado de cada paso y la fecha del día 8.

## Prueba 8. Android: instalar la confianza y el .p12, entrar con Chrome, contar los avisos, borrar datos, reiniciar y repetir a los 8 días

**Qué hacer**
1. El teléfono necesita **bloqueo de pantalla** (PIN, patrón o huella) para instalar certificados.
2. **Confianza**: en Chrome abre `http://DIRECCION:8080/confianza`, compara los primeros 8 y descarga.
   Ve a **Ajustes > Seguridad > Más ajustes > Cifrado y credenciales > Instalar un certificado >
   Certificado de CA** (el nombre cambia según la marca; busca "certificado" en Ajustes) y elige el archivo.
3. **Certificado del teléfono**: en el servidor `servidor-admin.ps1 movil -Plataforma android`.
4. En Chrome del teléfono abre la dirección que salió (antes de 5 minutos). Abre el archivo descargado
   o instálalo desde **Instalar un certificado > Certificado de usuario de VPN y apps**, con la contraseña.
5. Cierra Chrome, ábrelo en `https://DIRECCION:8443/`. Cuando pregunte, elige el certificado `Movil-android`.
6. **Cuenta los avisos**: cierra y abre Chrome 3 veces, y reinicia el teléfono una vez. Anota cuántas
   veces preguntó qué certificado usar.
7. Revocar (y `reactivar` en el servidor), borrar datos de Chrome (Ajustes de Chrome > Privacidad >
   Borrar datos de navegación > todo), reiniciar y abrir la página.
8. **A los 8 días**, abre la página otra vez.

**Si pasa**: sale **CERTIFICADO RECIBIDO** en todos los pasos; pregunta (un toque) como mucho una vez
cada vez que se reinicia el teléfono.

**Qué anotar**: marca y versión de Android, versión de Chrome, número de avisos en cada caso,
resultado de cada paso y la fecha del día 8.

## Prueba 9. Teléfonos: quitar el bloqueo de pantalla y comprobar si el certificado sigue

**Qué hacer** (en el iPhone y en el Android, ya con la prueba 7 u 8 hecha)
1. Quita el bloqueo de pantalla (Ajustes > Face ID/Touch ID y código > Desactivar código; en Android,
   Ajustes > Seguridad > Bloqueo de pantalla > Ninguno). El teléfono avisará que se borran credenciales: **anota el aviso exacto**.
2. Abre la página.
3. Vuelve a poner el bloqueo y abre la página otra vez.

**Si pasa**: la página sigue diciendo **CERTIFICADO RECIBIDO** (o se anota con claridad que se pierde).
Aquí no hay resultado "bueno" esperado: lo que importa es saber qué pasa.

**Qué anotar**: qué dijo el aviso, resultado tras quitarlo y tras ponerlo de nuevo, en cada teléfono.

## Prueba 10. Servidor en Windows y en Linux: aceptar un certificado autofirmado sin vencimiento

**Qué hacer**
1. Arranca el servidor en una **PC con Windows** (paso 0.3).
2. Desde una PC preparada, abre la página: el certificado de equipo es **autofirmado** y vence en el año
   **9999** (lo dice la fila "Vence").
3. Detén el servidor y arráncalo en una computadora con **Linux** (el mismo comando). Prepara la PC
   otra vez contra ese servidor (paso 0.5) y abre la página.
4. Opcional, para comparar: arranca con `--modo autofirmado` y prueba desde la PC y los teléfonos.

**Si pasa**: en los dos servidores sale **CERTIFICADO RECIBIDO**, con vencimiento 9999.

**Qué anotar**: versión de Windows o Linux del servidor, la fila **TLS** (Tls12 o Tls13), resultado.
En el modo autofirmado: qué equipos lo aceptaron.

## Prueba 11. iPhone, Android y Windows: aceptar una autoridad local sin vencimiento, con su límite de nombres, y seguir entrando después de renovar el certificado del servidor

**Qué hacer**
1. Con el servidor en `--modo autoridad` y la confianza ya instalada (pruebas 1, 7 y 8), abre la página
   en la PC, el iPhone y el Android. En la página, anota la fila **Certificado del servidor** (serie y vence).
2. En la computadora servidor: `servidor-admin.ps1 renovar` (o en otra ventana
   `dotnet run -c Release -- renovar --modo autoridad`). **No** cierres el servidor.
3. Espera 5 segundos. Cierra y abre el navegador en cada equipo y abre la página.

**Si pasa**: la **serie** del certificado del servidor cambió y los tres equipos siguen entrando sin
avisos y con **CERTIFICADO RECIBIDO**. La ventana del servidor dice `certificado del servidor en uso: serie …`.

**Qué anotar**: serie antes y después, resultado en cada equipo, si algún equipo mostró aviso de
seguridad. Si la autoridad (vence 9999) fue **rechazada** en algún equipo al instalarla, anota el mensaje:
eso decide si la autoridad de instalaciones nuevas no vence o se queda en 10 años.

## Prueba extra. Una PC con el método anterior (sin certificado de equipo) abre el sistema en Edge y Chrome SIN ventana de selección de certificado contra un servidor que pide certificado, también con otro certificado de cliente instalado en esa PC

**Qué hacer**
1. Usa una PC **sin** certificado de equipo y **sin** la política: ejecuta `limpiar.ps1` y luego
   `preparar.ps1 -Servidor ... -SoloConfianza` (solo confianza, sin política).
2. Abre la página en Edge y en Chrome.
3. Crea un certificado de **otra organización**: `crear-certificado-equipo.ps1 -Ajeno`
   (sujeto `O=Prueba-Ajena`, como si fuera de otro programa).
4. Cierra todos los navegadores y abre otra vez la página en Edge y Chrome.
5. Ahora pon la política (`preparar.ps1 -Servidor ... -SoloPolitica`), cierra y abre los navegadores
   y abre la página otra vez.

**Si pasa**: en los pasos 2, 4 y 5 **no aparece** la ventana "Seleccionar un certificado" y la página
dice **SIN CERTIFICADO**.

**Qué anotar**: en cada paso y navegador, si apareció la ventana. Si en el paso 4 aparece (es posible),
anota si la ventana ofrece el certificado ajeno y qué pasa si se pulsa **Cancelar**. Este resultado decide
si los equipos con el método anterior pueden convivir con el nuevo en la misma dirección.

---

## Sección M. Mac como puesto de trabajo (DEC-316)

El guion es `mac/preparar-equipo.sh`. Se abre la app **Terminal**, se entra a la carpeta y se
escribe cada orden. Si dice "permiso denegado": `chmod +x mac/preparar-equipo.sh`.

Lo que ya se comprobó en una Mac (macOS 27, Apple M2), sin navegador:
- `crear --se` crea la llave en el **Secure Enclave** y no se deja exportar (correcto).
- `crear --software` guarda la llave en el llavero, pero **sí se pudo exportar** aunque se pidió que
  no. En una Mac, solo `--se` cumple "no exportable".
- La preferencia de identidad (`preferencia`) **no** se pudo comprobar en esa Mac (dio error en un llavero
  de prueba). Si falla en la tuya, hazlo a mano: **Acceso a Llaveros**, clic derecho en el certificado
  `Equipo-…` > **Nueva preferencia de identidad…** y escribe `https://DIRECCION:8443/`.

### M0. Preparar la Mac

1. `./mac/preparar-equipo.sh estado` y guarda lo que muestra (versión, Secure Enclave, navegadores, MDM).
2. `./mac/preparar-equipo.sh confianza --servidor 192.168.1.50` (pide la contraseña de un administrador;
   compara la huella).

### M1. Certificado en el llavero, no exportable (Secure Enclave si se puede), con Chrome y Safari

**Qué hacer**: `./mac/preparar-equipo.sh crear` (usa el Secure Enclave si hay). Anota los primeros 8.
Cierra Safari y Chrome con `Cmd+Q`. Abre la página en **Safari** y en **Chrome**; si preguntan qué
certificado usar, elige `Equipo-…`.
**Si pasa**: **CERTIFICADO RECIBIDO** con los mismos primeros 8 en los dos navegadores.
**Qué anotar**: protección (`se` o `software`), si cada navegador ofreció el certificado, ventanas que salieron.
Si el certificado `--se` **no aparece** en algún navegador, repite con `crear --software` y anótalo.

### M2. Usuario sin administrador y con administrador

**Qué hacer**: repite M1 en una cuenta de macOS **estándar** (sin administrador) y en una **administradora**.
`confianza` necesita a un administrador: en la cuenta estándar, macOS pide usuario y contraseña de uno.
**Si pasa**: en las dos cuentas se crea y funciona el certificado.
**Qué anotar**: resultado en cada cuenta.

### M3. Selección sin perfil de configuración: política de Chrome

**Qué hacer**: `./mac/preparar-equipo.sh politica-chrome --url https://192.168.1.50:8443`. `Cmd+Q` a Chrome,
ábrelo en `chrome://policy` (pulsa **Volver a cargar políticas**) y luego en la página.
**Si pasa**: Chrome entra sin preguntar qué certificado usar.
**Qué anotar**: si `chrome://policy` muestra `AutoSelectCertificateForUrls` y con qué estado (es posible
que en una Mac **sin administrar** Chrome la ignore; eso es un resultado válido), y si preguntó.

### M4. Selección por preferencia de identidad del llavero (Safari y Chrome)

**Qué hacer**: `./mac/preparar-equipo.sh preferencia --url https://192.168.1.50:8443/` (o a mano, ver
arriba). `Cmd+Q` y abre la página en Safari y Chrome.
**Si pasa**: ninguno de los dos pregunta qué certificado usar.
**Qué anotar**: si la orden funcionó o se hizo a mano; resultado en cada navegador.

### M5. Aviso del llavero al usar la llave

**Qué hacer**: tras M1, cierra y abre cada navegador 3 veces y reinicia la Mac una vez.
**Qué anotar**: **cuántas veces** sale la ventana "… quiere firmar usando la llave …" o la que pide la
contraseña del llavero, en cada navegador, y si pulsar **Permitir siempre** la quita.
(Con `crear --software --sin-aviso` se da permiso de antemano a Safari y Chrome: compara.)

### M6. Cambio de contraseña

**Qué hacer**: Ajustes del Sistema > Usuarios y grupos: cambia la contraseña de la cuenta (sabiendo la
anterior). Luego, en otra vuelta, que otro administrador la **restablezca**. Abre la página tras cada cambio.
**Si pasa**: sigue saliendo **CERTIFICADO RECIBIDO**.
**Qué anotar**: resultado en cada caso; si macOS avisó que creó un llavero nuevo.

### M7. Borrar datos y reiniciar

**Qué hacer**: en Safari, Ajustes > Privacidad > **Gestionar datos de sitios web > Eliminar todo**, y
borra el historial; en Chrome, borrar datos de navegación (todo). Reinicia la Mac. Abre la página.
**Si pasa**: **CERTIFICADO RECIBIDO** con los mismos primeros 8.
**Qué anotar**: resultado en cada navegador.

### M8. Otra sesión de usuario

**Qué hacer**: entra con **otra** cuenta de macOS de la misma Mac y abre la página.
**Si pasa**: sale **SIN CERTIFICADO** (correcto: el certificado vive en la cuenta donde se creó).
**Qué anotar**: resultado.

### M9. Prueba extra en Mac: método anterior sin ventana de certificado

**Qué hacer**: en una cuenta **sin** certificado de equipo (o tras `limpiar`), con solo la confianza,
abre la página en Safari y Chrome. Luego `crear --ajeno` (certificado de otra organización), `Cmd+Q` y
ábrela otra vez.
**Si pasa**: no aparece la ventana para elegir certificado y la página dice **SIN CERTIFICADO**.
**Qué anotar**: si apareció la ventana en cada caso, y qué pasa al pulsar **Cancelar**.

---

## Limpieza (al terminar todas las pruebas)

- **Cada PC con Windows**, en cada cuenta donde se creó un certificado:
  `powershell -ExecutionPolicy Bypass -File .\limpiar.ps1` (pide administrador para quitar la
  política y la confianza). Luego `estado.ps1` debe decir "Ninguno" y "(no existe)" o sin entradas de la prueba.
- **Mac**: `./mac/preparar-equipo.sh limpiar` en cada cuenta donde se usó.
- **iPhone**: Ajustes > General > VPN y gestión de dispositivos: borra el perfil del certificado y el de la confianza.
- **Android**: Ajustes > Seguridad > Cifrado y credenciales > **Credenciales de usuario**: borra
  `Movil-android-…` y la autoridad `Fase0`.
- **Servidor**: `Ctrl+C` y luego `dotnet run -c Release -- borrar-datos` (borra las llaves de prueba).
