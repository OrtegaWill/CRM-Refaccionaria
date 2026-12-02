# Instalador del servidor de sucursal

Instala, actualiza y desinstala el servidor de una sucursal en **Windows** o en **Linux**, sin depender de internet para operar (SPEC-INS-001, DEC-085, ADR-016 §10). El mismo paquete sirve para instalar por primera vez, reinstalar sin cambios y actualizar.

Qué deja instalado: el servidor .NET (autocontenido), la aplicación web (el servidor la sirve desde el mismo origen), MySQL 8.4 (instalado por el guion o uno que ya exista), un servicio del sistema que arranca solo, una autoridad local propia de la sucursal y un certificado HTTPS del servidor con su nombre y su IP.

## Contenido del paquete

`plataforma-<versión>-linux-x64.tar.gz` y `plataforma-<versión>-win-x64.zip` (con su archivo `.sha256`). Cada uno trae `servidor/`, `wwwroot/` (aplicación web), `migraciones/` (guiones SQL por módulo), los guiones (`instalar`, `desinstalar`, `confiar-pc`), `VERSION`, `HUELLA` (suma del contenido: el instalador se niega si el paquete está alterado) y `descargas.txt`. **No lleva secretos**: ninguna contraseña, llave, certificado ni archivo de entorno; el empaquetador se cancela si encuentra uno.

Para armar un paquete (desarrollo o integración continua), desde la raíz del repositorio:

```bash
refaccionarias-platform/instalador/comun/empaquetar.sh --rid linux-x64 --version 1.0.0 --salida /ruta/paquetes   # o --rid win-x64
```

Necesita el SDK de .NET de `global.json` y Node de `.nvmrc` (compila la aplicación web con `npm ci`; con `--web <carpeta>` usa una ya compilada).

## Requisitos de la máquina

- **Linux:** x86_64 con systemd, `openssl`, `curl`, `tar`, `gzip`, `iproute2` (`ss`) y, para instalar MySQL, las bibliotecas `libaio` y `libnuma` de la distribución. Administrador (`sudo`).
- **Windows:** Windows 10 o Windows Server 2016 en adelante, 64 bits; PowerShell 5.1 o 7 abierto «como administrador»; para instalar MySQL, el Visual C++ Redistributable 2015-2022 x64. La carpeta de instalación no puede llevar espacios.
- Con MySQL **existente**: MySQL **8.4** y su cliente (`mysql` y `mysqldump`); una cuenta administradora, solo la primera vez.
- Internet solo para bajar MySQL (si se elige instalarlo). Sin internet, baje el archivo de `descargas.txt` en otra máquina y pásalo con `--paquete-mysql` (Linux) o `-PaqueteMysql` (Windows). Su suma SHA-256 se verifica siempre.

## Instalar

Los datos del negocio **no se inventan**: se piden como parámetros (BR-CORE-001) y el instalador se los pasa al comando `primera-configuracion` del servidor, que crea la organización, la empresa, la sucursal y el **primer administrador** (con una contraseña temporal de 48 horas que el instalador muestra una sola vez, solo por pantalla). Si ya estaba configurado, no cambia nada.

| Parámetro (Linux · Windows) | Qué es |
|---|---|
| `--sucursal-nombre` · `-SucursalNombre` | Nombre de la sucursal |
| `--sucursal-codigo` · `-SucursalCodigo` | Código corto de la sucursal (ejemplo `S1`) |
| `--direccion` · `-Direccion` | Nombre y/o IP con que las PCs abren la aplicación; varios, separados por coma (`servidor,192.168.1.10`). El certificado los lleva todos, más `localhost` y `127.0.0.1` |
| `--puerto` · `-Puerto` | Puerto HTTPS. 443 por omisión |
| `--mysql` · `-Mysql` | `instalar` (por omisión) o `existente` |
| `--carpeta` · `-Carpeta` | `/opt/plataforma` · `C:\Plataforma` |
| `--organizacion --razon-social --identificador-fiscal --zona-horaria --precios-con-impuesto si\|no --sucursal-codigo` | Datos de la organización, la empresa y la sucursal. Sin valores por omisión |
| `--admin-nombre-acceso --admin-nombre` | Primer administrador de la empresa |
| `--moneda` | Opcional (ISO 4217): sin ella rige la que el servidor trae por omisión, pendiente de confirmar con el negocio |
| `--primera-pc-nombre --primera-pc-tipo` | La PC cuyo código de activación se muestra al final |
| `--nombre-servicio`, `--base-datos`, `--mysql-anfitrion`, `--mysql-puerto`, `--mysql-admin-usuario`, `--paquete-mysql`, `--emitir-codigo` | Opcionales; ver `--ayuda` |

**Linux** (descomprimir el paquete y, dentro de su carpeta):

```bash
sudo ./instalar.sh --sucursal-nombre "Matriz" --sucursal-codigo S1 --direccion "servidor-matriz,192.168.1.10" \
  --organizacion "…" --razon-social "…" --identificador-fiscal "…" --zona-horaria America/Mexico_City \
  --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre "…" --primera-pc-nombre "Caja 1" --primera-pc-tipo caja
```

**Windows** (PowerShell como administrador, dentro de la carpeta del paquete; si la política de ejecución lo impide, `Set-ExecutionPolicy -Scope Process Bypass`):

```powershell
.\instalar.ps1 -SucursalNombre "Matriz" -SucursalCodigo S1 -Direccion "servidor-matriz,192.168.1.10" `
  -Organizacion "…" -RazonSocial "…" -IdentificadorFiscal "…" -ZonaHoraria America/Mexico_City `
  -PreciosConImpuesto si -AdminNombreAcceso admin -AdminNombre "…" -PrimeraPcNombre "Caja 1" -PrimeraPcTipo caja
```

Con un MySQL que ya existe: `--mysql existente --mysql-anfitrion HOST --mysql-puerto 3306 --mysql-admin-usuario root` y la contraseña en la variable de entorno `PLATAFORMA_MYSQL_ADMIN_CONTRASENA` (nunca como argumento). Solo se usa para crear la base y el usuario `plataforma_app`; no se guarda. Las reinstalaciones ya no la piden.

**Qué hace, en orden:** valida (administrador, sistema soportado, puerto libre) → genera las contraseñas → instala o prepara MySQL (base y usuario propios) → crea la autoridad local y el certificado → abre en el cortafuegos **solo el puerto elegido** (no lo desactiva) → instala el servicio, que **siempre** corre en «solo verificar» (ADR-014 D5: en operación normal el servidor no migra; si falta una migración, no arranca) → con el servicio detenido, aplica las migraciones con el comando **`migrar`** → crea la configuración inicial con **`primera-configuracion`** → arranca el servicio → comprueba que `GET /api/v1/core/salud` responde `ok` por HTTPS, por cada nombre y cada IP dados, que la aplicación web responde (también en rutas internas, con respaldo a `index.html`) y que el servicio queda configurado para arrancar con el sistema → muestra la **contraseña temporal del administrador** y **llama a `codigo-primera-pc`**, que entrega el código de activación (8 dígitos, un solo uso, 15 minutos). Ni la contraseña ni el código se escriben en el registro. Si el primer arranque falla, el instalador se detiene con el motivo; corregida la causa se vuelve a correr (es repetible).

Al terminar muestra la ruta de `autoridad-local.crt` y su **huella SHA-256**.

## Confianza en las PCs (HTTPS)

Una PC solo abre la aplicación sin advertencias, y solo puede activarse con su par de claves (contexto seguro), si confía en la autoridad local. Copie **solo** `autoridad-local.crt` (en `<carpeta>/pki/`) a la PC —nunca el contenido de `secretos/`— y corra, como administrador, el guion de su sistema; compare la huella con la que mostró el instalador:

- **Windows:** `.\confiar-pc.ps1 -Archivo .\autoridad-local.crt -Huella "AA:BB:…"` (instala el certificado en «Entidades de certificación raíz de confianza» de la máquina).
- **Linux:** `sudo ./confiar-pc.sh autoridad-local.crt --huella AA:BB:…` (usa `update-ca-certificates` o `update-ca-trust`; agrega también la base de navegadores del usuario si existe `certutil`).

Los guiones se niegan si el archivo no es una autoridad, si trae una llave privada o si la huella no coincide. Los nombres e IP de `--direccion` deben ser con los que se abre la aplicación; si cambia la dirección, reinstale con la nueva y se emite otro certificado (la autoridad no cambia, las PCs no repiten nada). **Firefox** usa su propio almacén: en `about:config` ponga `security.enterprise_roots.enabled` en `true`, o importe la autoridad en Ajustes → Certificados. Las tabletas y teléfonos no se cubren aquí.

## Reinstalar y actualizar

Correr el instalador con **la misma versión** no cambia nada: ni archivos, ni certificado, ni contraseñas, ni datos, ni reinicia el servicio, y no emite otro código (con `--emitir-codigo` sí; ver abajo). Con **otra versión**:

1. respaldo previo de la base (`<carpeta>/respaldos/AAAAMMDD-HHMMSS-v<versión anterior>.sql.gz`); si falla, no se cambia nada;
2. los archivos de la versión anterior pasan a `<carpeta>/previa/`;
3. con el servicio detenido, el comando `migrar` aplica las migraciones y el servicio arranca en «solo verificar»;
4. **si algo falla** (migración rota, el servidor no arranca, la verificación no pasa) el instalador detiene el servicio, **restaura los archivos y la base del respaldo**, arranca la versión anterior, la verifica y termina con error explicando qué pasó.

Una misma versión con contenido distinto se rechaza: cambie el número de versión. Los respaldos no se borran solos (DP-23, el respaldo programado completo, sigue pendiente).

## Primera configuración y comandos del servidor

- **Código de la primera PC:** lo muestra el instalador. Para otra PC o si se perdió: `sudo <carpeta>/comando.sh codigo-primera-pc --nombre "Caja 2" --tipo caja --sucursal S1` (Windows: `<carpeta>\comando.ps1 codigo-primera-pc …`). Si la sucursal ya tiene una PC activa pide `--confirmar`, que sirve para recuperarse si se perdieron todas. También `instalar … --emitir-codigo`.
- **Usuario bloqueado (DEC-101):** `sudo <carpeta>/comando.sh desbloquear-usuario --nombre-acceso ana`. Libera al bloqueado por intentos o por tres bloqueos en un día; no cambia su contraseña.

Los comandos `migrar`, `primera-configuracion`, `codigo-primera-pc` y `desbloquear-usuario` corren el mismo ejecutable del servidor, con la configuración del servicio, sin abrir red (ver `src/backend/LEEME.md`).

## Desinstalar

`sudo ./desinstalar.sh` · `.\desinstalar.ps1`: quita el servicio, MySQL como servicio (si lo instaló el guion) y la regla del cortafuegos de Windows, y borra el servidor, la aplicación web y las migraciones. **Conserva** la base, los respaldos, las contraseñas y la autoridad local, para poder reinstalar sobre lo mismo. Para borrar todo, incluida la base, hay que pedirlo y confirmarlo: `--borrar-todo --confirmo-borrar-todo` · `-BorrarTodo -ConfirmoBorrarTodo`. En Linux la regla de `ufw`/`firewalld` del puerto se quita a mano.

## Dónde queda cada cosa y cómo se protege

| | Linux (`/opt/plataforma`) | Windows (`C:\Plataforma`) |
|---|---|---|
| Contraseñas generadas (base de datos, certificado, administrador de MySQL) | `secretos/*.clave`, permisos 600, solo `root` | `secretos\*.dpapi`, protegidas con DPAPI de la máquina; carpeta solo para SYSTEM y Administradores |
| Llave de la autoridad local | `secretos/autoridad-local.key` (600). **No sale del servidor** | `secretos\autoridad-local.pfx` (protegida con su contraseña DPAPI) |
| Certificado público de la autoridad (lo que va a las PCs) | `pki/autoridad-local.crt` | `pki\autoridad-local.crt` |
| Certificado del servidor | `pki/servidor.pfx` (640, `root:<servicio>`) | `pki\servidor.pfx` |
| Configuración del servicio (`Plataforma__…`) | `configuracion/servidor.env`, 600 | valor `Environment` de la clave del servicio en el registro (`HKLM\SYSTEM\CurrentControlSet\Services\<nombre>`), solo SYSTEM y Administradores |
| Cuenta del servicio | usuario del sistema sin acceso interactivo | `NT AUTHORITY\LocalService` |
| Registro | `journalctl -u plataforma-sucursal`; `registro/instalacion.log` | Visor de eventos (Aplicación); `registro\instalacion.log` |

El servicio recibe su configuración por las variables `Plataforma__BaseDatos__CadenaConexion`, `Plataforma__Migraciones__Ruta`, `Plataforma__Migraciones__EjecutarAlArrancar`, `Plataforma__Https__Certificado`, `Plataforma__Https__Contrasena` y `Plataforma__Web__Ruta`, y `ASPNETCORE_ENVIRONMENT=Production`. MySQL escucha solo en `127.0.0.1`. La contraseña de MySQL, la del PFX y la llave de la autoridad **nunca** están en el repositorio ni en el paquete, y las contraseñas no salen en el registro de instalación.

En Windows el servicio recibe su configuración del registro, en una clave que ni siquiera la cuenta del servicio (`LocalService`) puede leer: la lee el administrador de servicios (SYSTEM) al arrancarlo. Las copias de las contraseñas que necesita el instalador están protegidas con DPAPI de la máquina.

## Recuperación

- **Falló la instalación limpia:** el instalador dice la causa. Corríjala y repita el mismo comando (es repetible: reutiliza contraseñas, autoridad y MySQL). Para empezar de cero, `desinstalar --borrar-todo`.
- **Falló una actualización y la restauración automática también:** el servicio quedó detenido. El respaldo está en `<carpeta>/respaldos/` y los archivos anteriores en `<carpeta>/previa/`. A mano: detener el servicio; devolver `previa/servidor`, `previa/wwwroot`, `previa/migraciones`, `previa/VERSION` y `previa/HUELLA` a `<carpeta>`; restaurar la base (`gunzip -c respaldo.sql.gz | mysql … plataforma`, después de `DROP DATABASE plataforma; CREATE DATABASE plataforma CHARACTER SET utf8mb4;`) con las credenciales de `plataforma_app` (la clave está en `secretos/`); poner `Plataforma__Migraciones__EjecutarAlArrancar=false` y arrancar el servicio.
- **El servidor no arranca tras reiniciar el equipo:** revise que MySQL esté en marcha (`systemctl status plataforma-sucursal-mysql` · servicio `…-mysql`), el registro del servicio y que el certificado no haya vencido (el instalador lo renueva solo al reinstalar cuando faltan menos de 30 días; vigencia de 2 años).
- **Se perdió la autoridad local (`secretos/`):** las PCs dejan de confiar. Hay que reinstalar con carpeta nueva o borrar `pki/` y `secretos/autoridad-local.*`, reinstalar y volver a correr `confiar-pc` en cada PC.
- **Se perdió la PC de mostrador o todas:** `comando.sh codigo-primera-pc --confirmar` y activar de nuevo (ver arriba).
- **MySQL existente sin acceso de administrador:** pida a quien lo administra que cree la base y el usuario `plataforma_app` con todos los privilegios sobre ella, y cuya contraseña quedará en `secretos/mysql-aplicacion.clave` (Linux) antes de correr el instalador.

## Pruebas

- `pruebas/probar-linux.sh` y `pruebas/probar-windows.ps1` instalan **de verdad** un paquete y comprueban la instalación limpia, la negativa con el puerto ocupado, HTTPS con la autoridad local (por nombre y por IP), el guion de confianza, los permisos de los secretos, la reinstalación idempotente (archivos, proceso, certificado y datos idénticos), la recuperación tras caerse el proceso, la actualización con respaldo y la restauración cuando una migración falla, y la desinstalación que conserva los datos. Úselos solo en una máquina de prueba.
- La integración continua (`.github/workflows/instalador.yml`) revisa los guiones, arma los dos paquetes con el servidor real y los prueba: Linux (MySQL instalado por el guion y MySQL existente) siempre; Windows (PowerShell 5.1 y 7) cuando el pull request deja de ser borrador (DEC-109).
- No se prueba en la integración continua: el reinicio real del equipo (se comprueba que el servicio esté habilitado para arrancar con el sistema y que se reponga solo si el proceso cae), distribuciones distintas de Ubuntu, ni Windows Server.

## Pendientes y supuestos

- Si el instalador se interrumpe después de `primera-configuracion` y antes de mostrar su contraseña, al repetirlo el servidor responde «ya estaba configurado» y no la vuelve a mostrar: use el restablecimiento de contraseña de un administrador, o `desinstalar --borrar-todo` y reinstale en una instalación aún vacía.
- El servicio de Windows es el nativo (el anfitrión usa `UseWindowsService`); no se usa ninguna envoltura.
- MySQL 8.4.13: la versión y la suma SHA-256 están en `comun/descargas.txt`; cuando Oracle retire esa versión de su sitio hay que actualizar la línea (bajar, calcular la suma, probar).
- Actualización automática desde el central, consola central y respaldo programado completo: fuera de alcance (V1 y DP-23).
