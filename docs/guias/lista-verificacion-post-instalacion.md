# Lista de verificación después de instalar (imprimible)

Marque cada casilla al cumplirla. Donde dice `<carpeta>` use la carpeta de instalación (sucursal: `/opt/plataforma` o `C:\Plataforma`; central: `/opt/plataforma-central`). Servicio de sucursal por omisión: `plataforma-sucursal`; del central: `plataforma-central`. Sin dominios, IP ni claves reales en este documento: anótelos en su propia copia impresa.

Fecha: ____ / ____ / ________   Instaló: ______________________   Equipo: ______________________

---

## A. Antes de instalar (ambos)

- [ ] Descargué el paquete y su archivo `.sha256` en la misma carpeta.
- [ ] La suma coincide: Linux `sha256sum -c <archivo>.sha256` · Windows `Get-FileHash <archivo> -Algorithm SHA256` y comparo con el `.sha256`. Dice `OK` / es idéntica.
- [ ] Desempaqueté en una carpeta a la que solo yo (administrador/root) puedo escribir.
- [ ] Tengo a la mano: razón social, identificador fiscal, zona horaria, nombre del administrador, y (sucursal) el nombre e IP del servidor.
- [ ] Hay una carpeta o disco **en otra unidad** ya conectado para los respaldos.
- [ ] Papel y lápiz (o gestor de contraseñas) para lo que el instalador muestra **una sola vez**.

## B. Al terminar el instalador de la SUCURSAL

Lo que el instalador muestra una sola vez (anótelo en el momento, en lugar seguro):

- [ ] Contraseña temporal del administrador (vale 48 horas): guardada.
- [ ] Código de activación de la primera PC: guardado.
- [ ] Clave de recuperación del respaldo (64 caracteres en grupos de 8): guardada **fuera del servidor**.
- [ ] Huella SHA-256 de la autoridad local (para las PCs): anotada.
- [ ] Código de salida: 0 (bien). Si fue 4, leí el aviso (catálogos del SAT pendientes) y repetí `<carpeta>/comando.sh cargar-catalogos-fiscales <carpeta>/catalogos/catalogos-sat.zip` (Windows: `comando.ps1`).

Servicios y salud:

- [ ] El servicio está activo: Linux `systemctl is-active plataforma-sucursal` · Windows `Get-Service PlataformaSucursal` = Running.
- [ ] MySQL activo: Linux `systemctl is-active plataforma-sucursal-mysql` · Windows servicio `…-mysql` = Running.
- [ ] El servicio arranca solo: reinicié el equipo una vez y volvió a funcionar sin intervención.
- [ ] Desde el propio servidor abre la aplicación en el navegador con `https://<nombre-o-IP>` y carga la pantalla de inicio de sesión.
- [ ] Entré con el administrador y la contraseña temporal y **cambié la contraseña**.

Datos de arranque:

- [ ] La organización, la empresa y la sucursal que aparecen son las correctas (nombre, código, zona horaria).
- [ ] Los catálogos del SAT están cargados (pantalla de catálogos fiscales no vacía; sin aviso de pendientes).
- [ ] `<carpeta>/comando.sh verificar-datos` (Windows `comando.ps1 verificar-datos`) termina con **Resultado: PASA**.

Seguridad:

- [ ] Solo el puerto elegido está abierto en el cortafuegos (443 por omisión).
- [ ] La carpeta `secretos/` y `configuracion/` no son legibles por usuarios comunes.
- [ ] No dejé copias del paquete ni del archivo con las contraseñas en carpetas compartidas.

## C. Cada PC (caja, mostrador, bodega)

- [ ] Copié `autoridad-local.crt` desde `<carpeta>/pki/` a la PC (USB o red de confianza).
- [ ] Verifiqué la huella antes de confiar: la de la PC coincide con la anotada en B.
- [ ] Ejecuté `confiar-pc` (Windows `.\confiar-pc.ps1 -Archivo .\autoridad-local.crt -Huella "AA:BB:…"` · Linux `sudo ./confiar-pc.sh autoridad-local.crt --huella AA:BB:…`).
- [ ] Abro `https://<nombre-o-IP>` en el navegador **sin** aviso de certificado.
- [ ] Activé la PC con su código de activación (el de la primera PC, o uno nuevo desde el portal de administración).
- [ ] Probé iniciar sesión y abrir una pantalla en esta PC.
- [ ] Anoté el nombre/IP con que abre cada caja: ______________________

Si la IP del servidor es dinámica: reservé su IP en el router (por MAC) **o** las PCs abren por nombre. Anotado: ______________________

## D. Respaldo (sucursal)

- [ ] El respaldo programado quedó configurado (destino, hora, días): ______________________
- [ ] El destino está en **otra unidad** que los datos y está conectado.
- [ ] Linux: `systemctl list-timers | grep respaldo` muestra el temporizador · Windows: la tarea `PlataformaSucursal-respaldo` existe en el Programador de tareas.
- [ ] Esperé a la primera corrida (o la forcé) y existe un archivo `.respaldo` en el destino con fecha de hoy.
- [ ] Probé que sé dónde está la clave de recuperación (sin ella no se restaura en otro equipo).
- [ ] Programé una fecha para **probar una restauración** en otro equipo o carpeta: ____ / ____ / ________

## E. Al terminar el instalador del CENTRAL (VPS)

- [ ] Antes de instalar: en Ubuntu 24.04 o más nuevo, `libaio1t64`, `libnuma1` y `libncurses6` instalados (el instalador crea el enlace `libaio.so.1` → `libaio.so.1t64`; vale para paquetes armados con IT-1269); en Ubuntu 22.04, `libaio1`, `libnuma1` y `libncurses6`. El DNS del dominio apunta al VPS; el puerto 80 está abierto; el destino de respaldo remoto está montado.
- [ ] Código de salida 0 (o 4 con avisos leídos).
- [ ] **Ceremonia de la clave de firma:** saqué **dos copias cifradas**, las guardé en **dos lugares distintos fuera del servidor y fuera del respaldo diario**, y escribí `COPIAS HECHAS`. Lugares: 1) ______________ 2) ______________
- [ ] Guardé la invitación del primer operador (se muestra una sola vez).
- [ ] Servicios activos: `systemctl is-active plataforma-central plataforma-central-caddy plataforma-central-mysql`.
- [ ] `https://<dominio>` abre el portal con certificado válido (candado, sin avisos).
- [ ] Revisé que el certificado se renueva solo (Caddy/ACME) y que el temporizador de alerta existe: `systemctl list-timers | grep alerta-certificado`.
- [ ] El respaldo remoto está programado y hubo una primera corrida correcta.
- [ ] El operador aceptó su invitación y entró al portal.
- [ ] El VPS: anoté hasta cuándo está asegurado: ____ / ____ / ________

## F. Enlazar sucursal y central (todavía NO)

- [ ] **No intentar `enlazar-central` con estos paquetes.** Una sucursal instalada de forma normal no sincroniza con un central cuyo portal creó otra empresa (hueco H-1, pendiente de construir). Hasta entonces cada sucursal opera sola.

## G. Después de la primera semana

- [ ] Los respaldos diarios aparecen todos los días en el destino.
- [ ] Probé una restauración completa en un equipo de prueba.
- [ ] Anoté quién custodia: clave de recuperación, copias de la clave de firma y contraseñas del administrador.
- [ ] Hay un calendario para: renovar el certificado de la sucursal (aviso en el instalador), revisar espacio en disco y probar restauración cada mes.

---

Si algo falla: anote el **mensaje exacto** y el **código de salida** del instalador y consulte `instalador/LEEME.md` (sección «Recuperación» y «Problemas conocidos») o avise a quien mantiene la plataforma.

## Comprobación automática (sucursal)

Complementa las secciones B y D; no las sustituye. Sobre una instalación recién hecha, un guion dice PASA, AVISO o FALLA (con la causa) por comprobación y termina con código distinto de 0 si algo falla. No escribe datos, no usa contraseñas y no imprime llaves. Sustituya `AA:BB:…` por la huella de la autoridad local que **mostró el instalador** (no la calcule del archivo).

Instalación por omisión (servicio `plataforma-sucursal` en Linux y `PlataformaSucursal` en Windows, puerto 443; si cambió alguno, agregue `--servicio` / `-Servicio` o `--url` / `-Url` con `https://127.0.0.1:<puerto>`):

- Linux, como administrador, desde la carpeta que contiene `instalador/`: `sudo instalador/pruebas/humo-posinstalacion.sh --carpeta /opt/plataforma --huella AA:BB:…`
- Windows, en PowerShell **como administrador**, desde la carpeta del guion (si la política de ejecución lo impide, antes `Set-ExecutionPolicy -Scope Process Bypass`): `.\humo-posinstalacion.ps1 -Carpeta C:\Plataforma -Huella AA:BB:…`

Demostración (tiene carpeta, servicio y puerto propios, y se indica con `--tipo demo` / `-Tipo demo`):

- Linux: `sudo instalador/pruebas/humo-posinstalacion.sh --carpeta /opt/plataforma-demo --servicio plataforma-demo --url https://127.0.0.1:8443 --huella AA:BB:… --tipo demo`
- Windows: `.\humo-posinstalacion.ps1 -Carpeta C:\PlataformaDemo -Servicio PlataformaDemo -Url https://127.0.0.1:8443 -Huella AA:BB:… -Tipo demo`
- Después de restablecer la demostración a limpia, use la misma línea **sin** `--tipo demo` / `-Tipo demo`.

Comprueba: servicio activo, salud y base de datos, carpeta de migraciones, versión instalada, certificado vigente (AVISO a 30 días o menos, FALLA si venció) y firmado por la autoridad local, huella igual a la del instalador, puerto de MySQL cerrado al exterior, ruta de respaldo escribible, rutas protegidas que responden 401 o 403 sin credencial, y la web con Taller encendido y (fuera de la demostración) sin `banderas.json`.

- [ ] El guion termina con **RESULTADO: PASA** (código 0), o leí cada AVISO y corregí cada FALLA.
